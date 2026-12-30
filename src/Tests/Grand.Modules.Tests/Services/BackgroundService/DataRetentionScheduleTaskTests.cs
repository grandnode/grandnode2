using Grand.Business.Core.Interfaces.Marketing.Contacts;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Infrastructure.Configuration;
using Grand.Module.ScheduledTasks.BackgroundServices;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.BackgroundService;

[TestClass]
public class DataRetentionScheduleTaskTests
{
    private Mock<IContactUsService> _contactUsService;
    private Mock<IQueuedEmailService> _queuedEmailService;

    public DataRetentionScheduleTaskTests()
    {
        _queuedEmailService = new Mock<IQueuedEmailService>();
        _contactUsService = new Mock<IContactUsService>();
    }

    private DataRetentionScheduleTask CreateTask(DataRetentionConfig config, QueuedEmailConfig? queuedEmailConfig = null)
    {
        return new DataRetentionScheduleTask(_queuedEmailService.Object, _contactUsService.Object, config,
            queuedEmailConfig ?? new QueuedEmailConfig(), new Mock<ILogger<DataRetentionScheduleTask>>().Object);
    }

    private static bool IsDaysAgo(DateTime date, int days)
    {
        return Math.Abs((date - DateTime.UtcNow.AddDays(-days)).TotalSeconds) < 5;
    }

    [TestMethod]
    public async Task Execute_DeletesOlderThanRetention()
    {
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = 30, ContactUsDays = 90 },
            new QueuedEmailConfig { RetryDelayMinutes = [10, 20] });

        await task.Execute(CancellationToken.None);

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.Is<DateTime>(d => IsDaysAgo(d, 30)), 3),
            Times.Once);
        _contactUsService.Verify(s => s.DeleteOlderThan(It.Is<DateTime>(d => IsDaysAgo(d, 90))), Times.Once);
    }

    [TestMethod]
    public async Task Execute_DefaultRetryDelays_GivesUpAfterTheirTries()
    {
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = 30 });

        await task.Execute(CancellationToken.None);

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.IsAny<DateTime>(), 7), Times.Once);
    }

    [TestMethod]
    public async Task Execute_Defaults_KeepEmailsFor90DaysAndContactMessagesFor365()
    {
        var task = CreateTask(new DataRetentionConfig());

        await task.Execute(CancellationToken.None);

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.Is<DateTime>(d => IsDaysAgo(d, 90)),
            It.IsAny<int>()), Times.Once);
        _contactUsService.Verify(s => s.DeleteOlderThan(It.Is<DateTime>(d => IsDaysAgo(d, 365))), Times.Once);
    }

    [TestMethod]
    public async Task Execute_RetentionZero_KeepsEverything()
    {
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = 0, ContactUsDays = 0 });

        await task.Execute(CancellationToken.None);

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.IsAny<DateTime>(), It.IsAny<int>()),
            Times.Never);
        _contactUsService.Verify(s => s.DeleteOlderThan(It.IsAny<DateTime>()), Times.Never);
    }

    [TestMethod]
    public async Task Execute_RetentionBeyondTheCalendar_KeepsEverything()
    {
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = int.MaxValue, ContactUsDays = 10_000_000 });

        await task.Execute(CancellationToken.None);

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.IsAny<DateTime>(), It.IsAny<int>()),
            Times.Never);
        _contactUsService.Verify(s => s.DeleteOlderThan(It.IsAny<DateTime>()), Times.Never);
    }

    [TestMethod]
    public async Task Execute_QueuedEmailsFail_StillDeletesContactMessagesAndFails()
    {
        var error = new InvalidOperationException();
        _queuedEmailService.Setup(s => s.DeleteSentOrFailedOlderThan(It.IsAny<DateTime>(), It.IsAny<int>()))
            .ThrowsAsync(error);
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = 30, ContactUsDays = 90 });

        var exception = await Assert.ThrowsExactlyAsync<AggregateException>(() => task.Execute(CancellationToken.None));

        Assert.AreSame(error, exception.InnerExceptions.Single());
        _contactUsService.Verify(s => s.DeleteOlderThan(It.IsAny<DateTime>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_Cancelled_DeletesNothing()
    {
        var task = CreateTask(new DataRetentionConfig { QueuedEmailDays = 30, ContactUsDays = 90 });

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task.Execute(new CancellationToken(true)));

        _queuedEmailService.Verify(s => s.DeleteSentOrFailedOlderThan(It.IsAny<DateTime>(), It.IsAny<int>()),
            Times.Never);
        _contactUsService.Verify(s => s.DeleteOlderThan(It.IsAny<DateTime>()), Times.Never);
    }
}
