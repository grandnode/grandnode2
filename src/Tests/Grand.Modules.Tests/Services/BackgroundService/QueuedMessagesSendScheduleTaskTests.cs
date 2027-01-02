using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain;
using Grand.Domain.Messages;
using Grand.Infrastructure.Configuration;
using Grand.Module.ScheduledTasks.BackgroundServices;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.BackgroundService;

[TestClass]
public class QueuedMessagesSendScheduleTaskTests
{
    private Mock<IEmailAccountService> _emailAccountServiceMock;
    private Mock<IEmailSender> _emailSenderMock;
    private Mock<ILogger<QueuedMessagesSendScheduleTask>> _loggerMock;
    private Mock<IQueuedEmailService> _queuedEmailServiceMock;
    private QueuedMessagesSendScheduleTask _task;

    public QueuedMessagesSendScheduleTaskTests()
    {
        _queuedEmailServiceMock = new Mock<IQueuedEmailService>();
        _emailSenderMock = new Mock<IEmailSender>();
        _emailAccountServiceMock = new Mock<IEmailAccountService>();
        _loggerMock = new Mock<ILogger<QueuedMessagesSendScheduleTask>>();
        _task = CreateTask(new QueuedEmailConfig());
    }

    [TestMethod]
    public async Task Execute_InovekExpectedMethods()
    {
        _queuedEmailServiceMock.Setup(c => c.SearchEmails(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
            It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(() => new PagedList<QueuedEmail>
            { new() { Bcc = "bcc", CC = "cc", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" } });
        _emailAccountServiceMock.Setup(c => c.GetEmailAccountById(It.IsAny<string>())).ReturnsAsync(new EmailAccount());

        await _task.Execute(CancellationToken.None);
        _emailSenderMock.Verify(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()
            , It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<string>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()), Times.Once);

        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(It.IsAny<QueuedEmail>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_AttachedFiles_SentWithTheEmail()
    {
        var file = new EmailAttachment { FileName = "reservations.ics", ContentType = "text/calendar", Content = [1] };
        _queuedEmailServiceMock.Setup(c => c.SearchEmails(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
            It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(() => new PagedList<QueuedEmail> {
            new() {
                EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example",
                AttachedFiles = [file]
            }
        });
        _emailAccountServiceMock.Setup(c => c.GetEmailAccountById(It.IsAny<string>())).ReturnsAsync(new EmailAccount());

        await _task.Execute(CancellationToken.None);

        _emailSenderMock.Verify(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<string>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
            It.Is<IEnumerable<EmailAttachment>>(x => x.Single() == file),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_ThrowExecption_InovekExpectedMethodsAndInsertLog()
    {
        _queuedEmailServiceMock.Setup(c => c.SearchEmails(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
            It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(() => new PagedList<QueuedEmail>
            { new() { Id = "qe1", Bcc = "bcc", CC = "cc", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" } });
        _emailAccountServiceMock.Setup(c => c.GetEmailAccountById(It.IsAny<string>())).ReturnsAsync(new EmailAccount());
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()
            , It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<string>>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Exception());

        await _task.Execute(CancellationToken.None);
        //the entry names the message, so a failed send can be found in the queue
        _loggerMock.Verify(c => c.Log(
            LogLevel.Error,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("qe1")),
            It.IsAny<Exception>(),
            (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()), Times.Once);
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(It.IsAny<QueuedEmail>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_CancelledAfterTheFirstMail_LeavesTheRestQueuedWithUnchangedTries()
    {
        var first = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        var second = new QueuedEmail { Id = "2", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = 1 };
        var third = new QueuedEmail { Id = "3", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        SetupQueue(first, second, third);
        using var cts = new CancellationTokenSource();
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()))
            .Callback(() => cts.Cancel())
            .Returns(Task.CompletedTask);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => _task.Execute(cts.Token));

        //the mail sent before the cancellation is recorded as sent
        Assert.IsNotNull(first.SentOnUtc);
        Assert.AreEqual(1, first.SentTries);
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(first), Times.Once);
        //the rest stay queued for the next run, without a used try
        Assert.IsNull(second.SentOnUtc);
        Assert.AreEqual(1, second.SentTries);
        Assert.IsNull(third.SentOnUtc);
        Assert.AreEqual(0, third.SentTries);
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(It.Is<QueuedEmail>(e => e != first)), Times.Never);
    }

    [TestMethod]
    public async Task Execute_CancelledMidSend_DoesNotCountTheInterruptedTry()
    {
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = 6 };
        SetupQueue(queuedEmail);
        using var cts = new CancellationTokenSource();
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()))
            .Returns(() => {
                cts.Cancel();
                return Task.FromCanceled(cts.Token);
            });

        await Assert.ThrowsAsync<OperationCanceledException>(() => _task.Execute(cts.Token));

        //the seventh try would have been the last one - an interrupted send must not use it up
        Assert.AreEqual(6, queuedEmail.SentTries);
        Assert.IsNull(queuedEmail.SentOnUtc);
        Assert.IsNull(queuedEmail.DontSendBeforeDateUtc);
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(It.IsAny<QueuedEmail>()), Times.Never);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 5)]
    [DataRow(2, 15)]
    [DataRow(3, 30)]
    [DataRow(4, 60)]
    [DataRow(5, 120)]
    public async Task Execute_SendFails_PostponesTheNextTryByAGrowingDelay(int sentTries, int expectedDelayMinutes)
    {
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = sentTries };
        SetupQueue(queuedEmail);
        SetupSendFailure();

        var before = DateTime.UtcNow;
        await _task.Execute(CancellationToken.None);
        var after = DateTime.UtcNow;

        Assert.AreEqual(sentTries + 1, queuedEmail.SentTries);
        Assert.IsNull(queuedEmail.SentOnUtc);
        Assert.IsNotNull(queuedEmail.DontSendBeforeDateUtc);
        Assert.IsTrue(queuedEmail.DontSendBeforeDateUtc >= before.AddMinutes(expectedDelayMinutes));
        Assert.IsTrue(queuedEmail.DontSendBeforeDateUtc <= after.AddMinutes(expectedDelayMinutes));
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(queuedEmail), Times.Once);
    }

    [TestMethod]
    public async Task Execute_LastTryFails_DoesNotPostponeTheMail()
    {
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = 6 };
        SetupQueue(queuedEmail);
        SetupSendFailure();

        await _task.Execute(CancellationToken.None);

        //no try is left, so there is nothing to wait for
        Assert.AreEqual(7, queuedEmail.SentTries);
        Assert.IsNull(queuedEmail.DontSendBeforeDateUtc);
    }

    [TestMethod]
    public async Task Execute_SendSucceeds_LeavesTheSendDateAlone()
    {
        var dontSendBefore = DateTime.UtcNow.AddMinutes(-10);
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = 2, DontSendBeforeDateUtc = dontSendBefore };
        SetupQueue(queuedEmail);

        await _task.Execute(CancellationToken.None);

        Assert.IsNotNull(queuedEmail.SentOnUtc);
        Assert.AreEqual(3, queuedEmail.SentTries);
        Assert.AreEqual(dontSendBefore, queuedEmail.DontSendBeforeDateUtc);
    }

    [TestMethod]
    public async Task Execute_SendsTheEmailsOfTheRunOverOpenConnections()
    {
        var first = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        var second = new QueuedEmail { Id = "2", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        SetupQueue(first, second);
        var calls = new List<string>();
        var connections = new Mock<IAsyncDisposable>();
        connections.Setup(c => c.DisposeAsync()).Callback(() => calls.Add("close")).Returns(ValueTask.CompletedTask);
        _emailSenderMock.Setup(c => c.KeepConnectionsOpen()).Callback(() => calls.Add("open")).Returns(connections.Object);
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("send"))
            .Returns(Task.CompletedTask);

        await _task.Execute(CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "open", "send", "send", "close" }, calls);
    }

    [TestMethod]
    public async Task Execute_LoadsOnlyMailsWithTriesLeftThatAreDue()
    {
        SetupQueue();

        await _task.Execute(CancellationToken.None);

        _queuedEmailServiceMock.Verify(c => c.SearchEmails(null, null, null, null, null, true, true, 7, false,
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_RetryDelaysFromConfig_UsesThemAndTheirTryLimit()
    {
        _task = CreateTask(new QueuedEmailConfig { RetryDelayMinutes = [10, 20] });
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = 1 };
        SetupQueue(queuedEmail);
        SetupSendFailure();

        var before = DateTime.UtcNow;
        await _task.Execute(CancellationToken.None);

        Assert.IsTrue(queuedEmail.DontSendBeforeDateUtc >= before.AddMinutes(20));
        Assert.IsTrue(queuedEmail.DontSendBeforeDateUtc <= DateTime.UtcNow.AddMinutes(20));
        _queuedEmailServiceMock.Verify(c => c.SearchEmails(null, null, null, null, null, true, true, 3, false,
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_EmptyRetryDelaysInConfig_UsesTheDefaults()
    {
        _task = CreateTask(new QueuedEmailConfig { RetryDelayMinutes = [] });
        SetupQueue();

        await _task.Execute(CancellationToken.None);

        _queuedEmailServiceMock.Verify(c => c.SearchEmails(null, null, null, null, null, true, true, 7, false,
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_SendFailsWithNegativeTries_CountsTheTryWithoutAPause()
    {
        var queuedEmail = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", SentTries = -1 };
        var next = new QueuedEmail { Id = "2", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        SetupQueue(queuedEmail, next);
        SetupSendFailure();

        await _task.Execute(CancellationToken.None);

        //a bad try count must not stop the run for the e-mails after it
        Assert.AreEqual(0, queuedEmail.SentTries);
        Assert.IsNull(queuedEmail.DontSendBeforeDateUtc);
        Assert.AreEqual(1, next.SentTries);
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(next), Times.Once);
    }

    [TestMethod]
    public async Task Execute_EmailWithInvoice_SendsItWithTheOtherAttachments()
    {
        var attachments = await SentAttachments(new QueuedEmail {
            EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", InvoiceDownloadId = "invoice", AttachedDownloads = ["template-attachment"]
        });

        CollectionAssert.AreEqual(new[] { "template-attachment", "invoice" }, attachments);
    }

    [TestMethod]
    public async Task Execute_EmailWithoutInvoice_SendsOnlyTheOtherAttachments()
    {
        var attachments = await SentAttachments(new QueuedEmail {
            EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example", AttachedDownloads = ["template-attachment"]
        });

        CollectionAssert.AreEqual(new[] { "template-attachment" }, attachments);
    }

    [TestMethod]
    public async Task Execute_SendTryNotSaved_LogsItAndGoesOnWithTheNextEmails()
    {
        var first = new QueuedEmail { Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        var next = new QueuedEmail { Id = "2", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example" };
        SetupQueue(first, next);
        _emailAccountServiceMock.Setup(c => c.GetEmailAccountById(It.IsAny<string>())).ReturnsAsync(new EmailAccount());
        var exception = new InvalidOperationException("database down");
        _queuedEmailServiceMock.Setup(c => c.UpdateSendTry(first)).ThrowsAsync(exception);

        await _task.Execute(CancellationToken.None);

        //one write that fails must not leave the rest of the batch unsent
        _queuedEmailServiceMock.Verify(c => c.UpdateSendTry(next), Times.Once);
        _loggerMock.Verify(c => c.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("1")), exception,
            (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_AttachmentListsStoredAsNull_SendsTheEmail()
    {
        //a document whose lists were stored as null is sent, not counted as a failed try
        var queuedEmail = new QueuedEmail {
            Id = "1", EmailAccountId = "id", From = "store@shop.example", To = "customer@shop.example",
            AttachedDownloads = null!, AttachedFiles = null!, InvoiceDownloadId = "invoice"
        };

        var attachments = await SentAttachments(queuedEmail);

        CollectionAssert.AreEqual(new[] { "invoice" }, attachments);
        Assert.IsNotNull(queuedEmail.SentOnUtc);
    }

    private async Task<string[]?> SentAttachments(QueuedEmail queuedEmail)
    {
        SetupQueue(queuedEmail);
        string[]? attachments = null;
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()))
            .Callback((EmailAccount _, string _, string _, string _, string _, string _, string _, string _, string _,
                IEnumerable<string> _, IEnumerable<string> _, string _, string _, IEnumerable<string> downloads,
                IEnumerable<EmailAttachment> _, CancellationToken _) => attachments = downloads.ToArray())
            .Returns(Task.CompletedTask);

        await _task.Execute(CancellationToken.None);

        return attachments;
    }

    private QueuedMessagesSendScheduleTask CreateTask(QueuedEmailConfig queuedEmailConfig)
    {
        return new QueuedMessagesSendScheduleTask(_queuedEmailServiceMock.Object, _emailSenderMock.Object,
            _loggerMock.Object, _emailAccountServiceMock.Object, queuedEmailConfig);
    }

    private void SetupSendFailure()
    {
        _emailSenderMock.Setup(c => c.SendEmail(It.IsAny<EmailAccount>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<EmailAttachment>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("Connection refused"));
    }

    private void SetupQueue(params QueuedEmail[] queuedEmails)
    {
        _queuedEmailServiceMock.Setup(c => c.SearchEmails(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
            It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(() => new PagedList<QueuedEmail>(queuedEmails, 0, 500));
        _emailAccountServiceMock.Setup(c => c.GetEmailAccountById(It.IsAny<string>())).ReturnsAsync(new EmailAccount());
    }
}