using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Messages.Services;
using Grand.Domain.Messages;
using MailKit.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Grand.Business.Messages.Tests.Services;

[TestClass]
public class EmailSenderTests
{
    private Mock<IDownloadService> _downloadService;
    private Mock<IMimeMappingService> _mimeMappingService;
    private EmailSender _sender;

    public EmailSenderTests()
    {
        _downloadService = new Mock<IDownloadService>();
        _mimeMappingService = new Mock<IMimeMappingService>();

        _sender = new EmailSender(_downloadService.Object, _mimeMappingService.Object);
    }

    [TestMethod]
    public void SendEmailTest()
    {
        Assert.ThrowsExactlyAsync<SocketException>(async () =>
            await _sender.SendEmail(new EmailAccount { Host = "admin@admin.com" }, "subject", "body", "admin@store.com",
                "admin store", "customer@email.com", "Customer name"));
    }

    [TestMethod]
    public async Task SendEmail_CertificateValidationOn_RefusesAnUntrustedServerCertificate()
    {
        using var server = new TlsSmtpServer();

        await Assert.ThrowsExactlyAsync<SslHandshakeException>(() => Send(server, true));

        Assert.IsFalse(await server.Session);
    }

    [TestMethod]
    public async Task SendEmail_CertificateValidationOff_SendsToAnUntrustedServerCertificate()
    {
        using var server = new TlsSmtpServer();

        await Send(server, false);

        Assert.IsTrue(await server.Session);
    }

    private Task Send(TlsSmtpServer server, bool validateCertificate)
    {
        var emailAccount = new EmailAccount {
            Host = "127.0.0.1",
            Port = server.Port,
            SecureSocketOptionsId = (int)SecureSocketOptions.SslOnConnect,
            Username = "user",
            Password = "password",
            UseServerCertificateValidation = validateCertificate
        };

        return _sender.SendEmail(emailAccount, "subject", "body", "admin@store.com", "admin store",
            "customer@email.com", "Customer name", cancellationToken: server.Timeout);
    }

    /// <summary>
    ///     One SMTP session over TLS on the loopback interface, with a certificate no machine trusts
    /// </summary>
    private sealed class TlsSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(30));
        private readonly X509Certificate2 _certificate = CreateSelfSignedCertificate();

        public TlsSmtpServer()
        {
            _listener.Start();
            Session = Serve();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public CancellationToken Timeout => _timeout.Token;

        /// <summary>True when the client delivered a message</summary>
        public Task<bool> Session { get; }

        public void Dispose()
        {
            _listener.Stop();
            _timeout.Dispose();
            _certificate.Dispose();
        }

        private async Task<bool> Serve()
        {
            var delivered = false;
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(Timeout);
                await using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions {
                    ServerCertificate = _certificate
                }, Timeout);

                using var reader = new StreamReader(tls, Encoding.ASCII);
                await using var writer = new StreamWriter(tls, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

                await writer.WriteLineAsync("220 localhost");
                var readingData = false;
                while (await reader.ReadLineAsync(Timeout) is { } line)
                {
                    if (readingData)
                    {
                        if (line != ".") continue;
                        readingData = false;
                        delivered = true;
                        await writer.WriteLineAsync("250 OK");
                        continue;
                    }

                    var command = line.Split(' ')[0].ToUpperInvariant();
                    readingData = command == "DATA";
                    await writer.WriteLineAsync(command switch {
                        "EHLO" => "250-localhost\r\n250 AUTH PLAIN",
                        "AUTH" => "235 OK",
                        "DATA" => "354 Send the message",
                        "QUIT" => "221 Bye",
                        _ => "250 OK"
                    });
                    if (command == "QUIT") break;
                }
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException)
            {
                //the client dropped the connection
            }

            return delivered;
        }

        private static X509Certificate2 CreateSelfSignedCertificate()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(1));
            //Windows cannot serve TLS with a key that only exists in memory, so load it back from PKCS#12
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        }
    }
}