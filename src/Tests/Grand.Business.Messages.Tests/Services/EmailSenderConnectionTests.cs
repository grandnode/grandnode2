using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Messages.Services;
using Grand.Domain.Messages;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Grand.Business.Messages.Tests.Services;

[TestClass]
public class EmailSenderConnectionTests
{
    private readonly EmailSender _sender = new(Mock.Of<IDownloadService>(), Mock.Of<IMimeMappingService>());
    private SmtpServer _server = null!;

    [TestInitialize]
    public void Initialize()
    {
        _server = new SmtpServer();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _server.Dispose();
    }

    [TestMethod]
    public async Task SendEmail_ByDefault_ConnectsForEveryEmail()
    {
        await Send(Account());
        await Send(Account());

        Assert.AreEqual(2, _server.Connections);
        Assert.AreEqual(2, _server.Delivered);
        Assert.AreEqual(2, _server.Quits);
    }

    [TestMethod]
    public async Task KeepConnectionsOpen_SendsTheEmailsOverOneConnectionAndClosesIt()
    {
        await using (_sender.KeepConnectionsOpen())
        {
            await Send(Account());
            await Send(Account());
            await Send(Account());

            Assert.AreEqual(0, _server.Quits);
        }

        Assert.AreEqual(1, _server.Connections);
        Assert.AreEqual(3, _server.Delivered);
        Assert.AreEqual(1, _server.Quits);

        //the next e-mail is on its own again
        await Send(Account());
        Assert.AreEqual(2, _server.Connections);
    }

    [TestMethod]
    public async Task KeepConnectionsOpen_OtherSignIn_HasAConnectionOfItsOwn()
    {
        await using var connections = _sender.KeepConnectionsOpen();

        await Send(Account("first"));
        await Send(Account("second"));
        await Send(Account("first"));

        Assert.AreEqual(2, _server.Connections);
        Assert.AreEqual(3, _server.Delivered);
    }

    [TestMethod]
    public async Task KeepConnectionsOpen_ServerClosedTheConnection_SendsOverANewOne()
    {
        _server.CloseAfterAnEmail = true;
        await using var connections = _sender.KeepConnectionsOpen();

        await Send(Account());
        await Send(Account());

        Assert.AreEqual(2, _server.Connections);
        Assert.AreEqual(2, _server.Delivered);
    }

    [TestMethod]
    [DataRow("MAIL", "421 Too many emails on this connection")]
    [DataRow("MAIL", "452 Too many emails on this connection")]
    [DataRow("RCPT", "452 Too many recipients on this connection")]
    public async Task KeepConnectionsOpen_ServerTakesNoMoreOverAConnection_SendsOverANewOne(string command,
        string reply)
    {
        _server.Refuse = (line, sentOverTheConnection) =>
            sentOverTheConnection > 0 && line.StartsWith(command, StringComparison.Ordinal) ? reply : null;
        await using var connections = _sender.KeepConnectionsOpen();

        await Send(Account());
        await Send(Account());

        Assert.AreEqual(2, _server.Connections);
        Assert.AreEqual(2, _server.Delivered);
    }

    [TestMethod]
    public async Task KeepConnectionsOpen_RecipientRefusedOnANewConnection_IsNotTriedAgain()
    {
        _server.Refuse = (line, _) => line.StartsWith("RCPT", StringComparison.Ordinal) ? "550 No such user" : null;
        await using var connections = _sender.KeepConnectionsOpen();

        await Assert.ThrowsExactlyAsync<SmtpCommandException>(() => Send(Account()));

        Assert.AreEqual(1, _server.Connections);
    }

    [TestMethod]
    [DataRow("451 Try again later")]
    [DataRow(null)]
    public async Task KeepConnectionsOpen_FailureAfterTheEmailWasHandedOver_DoesNotSendItAgain(string? reply)
    {
        _server.ReplyToData = sentOverTheConnection => sentOverTheConnection > 0 ? reply : "250 OK";
        await using var connections = _sender.KeepConnectionsOpen();
        await Send(Account());

        //the server has the whole e-mail: it may deliver it whatever it answers, or does not
        await Assert.ThrowsAsync<Exception>(() => Send(Account()));

        Assert.AreEqual(1, _server.Connections);
        Assert.AreEqual(2, _server.Received);

        //the failed connection is not used again
        _server.ReplyToData = _ => "250 OK";
        await Send(Account());
        Assert.AreEqual(2, _server.Connections);
    }

    private EmailAccount Account(string userName = "user")
    {
        return new EmailAccount {
            Host = "127.0.0.1",
            Port = _server.Port,
            SecureSocketOptionsId = (int)SecureSocketOptions.None,
            Username = userName,
            Password = "password"
        };
    }

    private Task Send(EmailAccount emailAccount)
    {
        return _sender.SendEmail(emailAccount, "subject", "body", "admin@store.com", "admin store",
            "customer@email.com", "Customer name", cancellationToken: _server.Timeout);
    }

    /// <summary>
    ///     Plain SMTP on the loopback interface, counting what it was asked to do
    /// </summary>
    private sealed class SmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(30));
        private int _connections;
        private int _delivered;
        private int _quits;
        private int _received;

        public SmtpServer()
        {
            _listener.Start();
            _ = Accept();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public CancellationToken Timeout => _timeout.Token;
        public int Connections => _connections;

        /// <summary>E-mails whose content arrived</summary>
        public int Received => _received;

        /// <summary>E-mails answered with 250</summary>
        public int Delivered => _delivered;

        public int Quits => _quits;

        public bool CloseAfterAnEmail { get; set; }

        /// <summary>The reply to refuse a command with, given the e-mails delivered over its connection</summary>
        public Func<string, int, string?> Refuse { get; set; } = (_, _) => null;

        /// <summary>The reply to the content of an e-mail; null drops the connection without one</summary>
        public Func<int, string?> ReplyToData { get; set; } = _ => "250 OK";

        public void Dispose()
        {
            _listener.Stop();
            _timeout.Cancel();
            _timeout.Dispose();
        }

        private async Task Accept()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(Timeout);
                    Interlocked.Increment(ref _connections);
                    _ = Serve(client, Timeout);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                //the test is over
            }
        }

        private async Task Serve(TcpClient client, CancellationToken cancellationToken)
        {
            try
            {
                using var _ = client;
                using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
                await using var writer = new StreamWriter(client.GetStream(), Encoding.ASCII)
                    { NewLine = "\r\n", AutoFlush = true };

                await writer.WriteLineAsync("220 localhost");
                var readingData = false;
                var sent = 0;
                //commands out of order are refused, as a server that refused the sender refuses what follows it
                var sender = false;
                var recipient = false;
                while (await reader.ReadLineAsync(cancellationToken) is { } line)
                {
                    if (readingData)
                    {
                        if (line != ".") continue;
                        readingData = false;
                        Interlocked.Increment(ref _received);
                        var reply = ReplyToData(sent);
                        if (reply == null) break;
                        if (reply.StartsWith("250", StringComparison.Ordinal))
                        {
                            sent++;
                            Interlocked.Increment(ref _delivered);
                        }

                        await writer.WriteLineAsync(reply);
                        if (CloseAfterAnEmail) break;
                        continue;
                    }

                    var command = line.Split(' ')[0].ToUpperInvariant();
                    if (command == "MAIL") sender = recipient = false;
                    if (Refuse(line, sent) is { } refusal)
                    {
                        await writer.WriteLineAsync(refusal);
                        continue;
                    }

                    if (command == "RCPT" && !sender || command == "DATA" && !recipient)
                    {
                        await writer.WriteLineAsync("503 Bad sequence of commands");
                        continue;
                    }

                    sender |= command == "MAIL";
                    recipient |= command == "RCPT";
                    readingData = command == "DATA";
                    //counted before the reply, which the client waits for
                    if (command == "QUIT") Interlocked.Increment(ref _quits);
                    await writer.WriteLineAsync(command switch {
                        "EHLO" => "250-localhost\r\n250-PIPELINING\r\n250 AUTH PLAIN",
                        "AUTH" => "235 OK",
                        "DATA" => "354 Send the message",
                        "QUIT" => "221 Bye",
                        _ => "250 OK"
                    });
                    if (command == "QUIT") break;
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                //the client dropped the connection, or the test is over
            }
        }
    }
}
