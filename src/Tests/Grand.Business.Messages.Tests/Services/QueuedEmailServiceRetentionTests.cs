using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Messages.Services;
using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Messages;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Messages.Tests.Services;

/// <summary>
///     The retention filter runs on the database, so it is checked on both MongoDB and LiteDB
/// </summary>
[TestClass]
public class QueuedEmailServiceRetentionTests
{
    private const int MaxSendTries = 3;
    private static readonly DateTime Cutoff = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Before = Cutoff.AddDays(-10);
    private static readonly DateTime After = Cutoff.AddDays(10);

    private Mock<IDownloadService> _downloadService = null!;
    private IRepository<QueuedEmail> _repository = null!;
    private QueuedEmailService _service = null!;

    private async Task Init(string database)
    {
        _repository = database == "mongo"
            ? new MongoDBRepositoryTest<QueuedEmail>()
            : new LiteDBRepositoryMock<QueuedEmail>();
        await _repository.ClearAsync();
        _downloadService = new Mock<IDownloadService>();
        _service = new QueuedEmailService(_repository, _downloadService.Object, new Mock<IMediator>().Object,
            new Mock<ILogger<QueuedEmailService>>().Object);
    }

    private async Task Add(string subject, DateTime createdOnUtc, DateTime? sentOnUtc = null, int sentTries = 0,
        string? invoiceDownloadId = null)
    {
        var email = new QueuedEmail {
            Subject = subject, To = "anna@shop.com", SentOnUtc = sentOnUtc, SentTries = sentTries,
            InvoiceDownloadId = invoiceDownloadId
        };
        await _repository.InsertAsync(email);
        //the repository stamps the insert date, so the date is set afterwards
        email.CreatedOnUtc = createdOnUtc;
        await _repository.UpdateAsync(email);
    }

    private string[] Kept()
    {
        return _repository.Table.Select(x => x.Subject!).ToList().Order().ToArray();
    }

    [TestMethod]
    [DataRow("mongo")]
    [DataRow("litedb")]
    public async Task DeleteSentOrFailedOlderThan_DeletesOldSentAndGivenUp_KeepsTheRest(string database)
    {
        await Init(database);
        await Add("sent-old", Before, Before.AddMinutes(1), 1);
        await Add("given-up-old", Before, sentTries: MaxSendTries);
        await Add("sent-new", Before, After, 2);
        await Add("given-up-new", After, sentTries: MaxSendTries);
        await Add("waiting-old", Before, sentTries: MaxSendTries - 1);
        await Add("never-tried-old", Before);

        await _service.DeleteSentOrFailedOlderThan(Cutoff, MaxSendTries);

        CollectionAssert.AreEqual(new[] { "given-up-new", "never-tried-old", "sent-new", "waiting-old" }, Kept());
    }

    [TestMethod]
    [DataRow("mongo")]
    [DataRow("litedb")]
    public async Task DeleteSentOrFailedOlderThan_DeletesTheInvoicesOfTheDeletedEmailsOnly(string database)
    {
        await Init(database);
        await Add("sent-old", Before, Before.AddMinutes(1), 1, "old-invoice");
        await Add("waiting-old", Before, invoiceDownloadId: "waiting-invoice");

        await _service.DeleteSentOrFailedOlderThan(Cutoff, MaxSendTries);

        CollectionAssert.AreEqual(new[] { "waiting-old" }, Kept());
        _downloadService.Verify(c => c.DeleteDownloadById("old-invoice"), Times.Once);
        _downloadService.Verify(c => c.DeleteDownloadById(It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    [DataRow("mongo")]
    [DataRow("litedb")]
    public async Task DeleteSentOrFailedOlderThan_InvoiceNotDeleted_KeepsItsEmail(string database)
    {
        await Init(database);
        _downloadService.Setup(c => c.DeleteDownloadById("broken-invoice")).ThrowsAsync(new IOException());
        await Add("broken-old", Before, Before.AddMinutes(1), 1, "broken-invoice");
        await Add("sent-old", Before, Before.AddMinutes(1), 1, "old-invoice");

        await _service.DeleteSentOrFailedOlderThan(Cutoff, MaxSendTries);

        CollectionAssert.AreEqual(new[] { "broken-old" }, Kept());
    }

    [TestMethod]
    [DataRow("mongo")]
    [DataRow("litedb")]
    public async Task DeleteSentOrFailedOlderThan_MoreThanOneBatch_DeletesAllButTheKept(string database)
    {
        await Init(database);
        _downloadService.Setup(c => c.DeleteDownloadById("broken-invoice")).ThrowsAsync(new IOException());
        //the kept emails come first, so a batch that skipped them wrongly would leave others behind
        await Add("broken-1", Before, Before.AddMinutes(1), 1, "broken-invoice");
        await Add("broken-2", Before, Before.AddMinutes(1), 1, "broken-invoice");
        for (var i = 0; i < 1100; i++)
            await Add("sent-old", Before, Before.AddMinutes(1), 1, i % 2 == 0 ? $"invoice-{i}" : null);

        await _service.DeleteSentOrFailedOlderThan(Cutoff, MaxSendTries);

        CollectionAssert.AreEqual(new[] { "broken-1", "broken-2" }, Kept());
    }
}
