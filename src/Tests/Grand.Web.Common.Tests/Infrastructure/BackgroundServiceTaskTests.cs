using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using System.Diagnostics;
using Grand.Domain.Tasks;
using Grand.Infrastructure;
using Grand.Infrastructure.Diagnostics;
using Grand.Web.Common.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using static Grand.Web.Common.Infrastructure.BackgroundServiceTask;

namespace Grand.Web.Common.Tests.Infrastructure;

[TestClass]
public class BackgroundServiceTaskTests
{
    private const string TaskName = "TestTask";

    private Mock<IScheduleTaskService> _scheduleTaskServiceMock;
    private Mock<IScheduleTask> _scheduleTaskMock;
    private Mock<ISettingService> _settingServiceMock;
    private ScheduleTask _task;
    private IServiceProvider _serviceProvider;

    public BackgroundServiceTaskTests()
    {
        _task = new ScheduleTask {
            Id = "1",
            ScheduleTaskName = TaskName,
            Enabled = true,
            TimeInterval = 60
        };

        _scheduleTaskServiceMock = new Mock<IScheduleTaskService>();
        _scheduleTaskServiceMock.Setup(s => s.GetTaskByName(TaskName)).ReturnsAsync(_task);
        _scheduleTaskServiceMock.Setup(s => s.UpdateTask(It.IsAny<ScheduleTask>()))
            .Returns(Task.CompletedTask);

        _scheduleTaskMock = new Mock<IScheduleTask>();
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        _settingServiceMock = new Mock<ISettingService>();

        var storeContextSetter = new Mock<IStoreContextSetter>();
        storeContextSetter.Setup(s => s.InitializeStoreContext(It.IsAny<string>()))
            .ReturnsAsync(Mock.Of<IStoreContext>());
        var workContextSetter = new Mock<IWorkContextSetter>();
        workContextSetter.Setup(s => s.InitializeWorkContext(It.IsAny<string>()))
            .ReturnsAsync(Mock.Of<IWorkContext>());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_scheduleTaskServiceMock.Object);
        services.AddKeyedSingleton(TaskName, _scheduleTaskMock.Object);
        services.AddSingleton(_settingServiceMock.Object);
        services.AddSingleton(Mock.Of<IContextAccessor>());
        services.AddSingleton(storeContextSetter.Object);
        services.AddSingleton(workContextSetter.Object);
        _serviceProvider = services.BuildServiceProvider();
    }

    [TestMethod]
    public async Task ExecuteAsync_ClaimWon_ExecutesTaskAndPersistsResult()
    {
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        _scheduleTaskMock.Verify(t => t.Execute(It.IsAny<CancellationToken>()), Times.Once);
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, It.IsAny<string>(), true,
            It.IsAny<DateTime>(), false), Times.Once);
        //a write of the whole entity read before the run would revert admin edits made during it
        _scheduleTaskServiceMock.Verify(s => s.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
    }

    [TestMethod]
    public async Task ExecuteAsync_ClaimWon_LeasesTheRunAndReleasesItWhenDone()
    {
        DateTime? claimedRunStartUtc = null, claimedLeasedUntilUtc = null;
        string? claimingInstanceId = null;
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .Callback<string, DateTime?, DateTime, DateTime, string>((_, _, runStartUtc, leasedUntilUtc, instanceId) => {
                claimedRunStartUtc = runStartUtc;
                claimedLeasedUntilUtc = leasedUntilUtc;
                claimingInstanceId = instanceId;
            })
            .ReturnsAsync(true);

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        Assert.AreEqual(ScheduleTaskLease.Duration, claimedLeasedUntilUtc - claimedRunStartUtc);
        //released as the instance that claimed the run - a takeover by another instance is left alone
        Assert.IsNotNull(claimingInstanceId);
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, claimingInstanceId, It.IsAny<bool>(),
            It.IsAny<DateTime>(), It.IsAny<bool>()), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_TaskFailsAndStopsOnError_RecordsFailureAndDisablesTask()
    {
        _task.StopOnError = true;
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("task failure"));

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, It.IsAny<string>(), false,
            It.IsAny<DateTime>(), true), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_ClaimWon_TaskSeesBackgroundWorkAndStoreContext()
    {
        _task.StoreId = "store-1";
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);

        var storeContext = Mock.Of<IStoreContext>();
        var workContext = Mock.Of<IWorkContext>();
        var storeContextSetter = new Mock<IStoreContextSetter>();
        storeContextSetter.Setup(s => s.InitializeStoreContext("store-1")).ReturnsAsync(storeContext);
        var workContextSetter = new Mock<IWorkContextSetter>();
        workContextSetter.Setup(s => s.InitializeWorkContext("store-1")).ReturnsAsync(workContext);

        //the real AsyncLocal-backed accessor - a mock cannot show whether the values flow into Execute
        var contextAccessor = new ContextAccessor();
        IWorkContext? seenWorkContext = null;
        IStoreContext? seenStoreContext = null;
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>())).Returns(async (CancellationToken _) => {
            await Task.Yield();
            seenWorkContext = contextAccessor.WorkContext;
            seenStoreContext = contextAccessor.StoreContext;
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_scheduleTaskServiceMock.Object);
        services.AddKeyedSingleton(TaskName, _scheduleTaskMock.Object);
        services.AddSingleton(_settingServiceMock.Object);
        services.AddSingleton<IContextAccessor>(contextAccessor);
        services.AddSingleton(storeContextSetter.Object);
        services.AddSingleton(workContextSetter.Object);

        var service = new BackgroundServiceTask(TaskName, services.BuildServiceProvider());
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        Assert.AreSame(workContext, seenWorkContext);
        Assert.AreSame(storeContext, seenStoreContext);
    }

    [TestMethod]
    public async Task ExecuteAsync_ClaimLost_DoesNotExecuteAndDoesNotPersist()
    {
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.TryClaimTaskRun)));
        //give the loop a moment to (incorrectly) execute the task if the guard is broken
        await Task.Delay(200);
        cts.Cancel();

        _scheduleTaskMock.Verify(t => t.Execute(It.IsAny<CancellationToken>()), Times.Never);
        //losing instance must not overwrite the winner's data with a stale entity
        _scheduleTaskServiceMock.Verify(s => s.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>(), It.IsAny<DateTime>(), It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public async Task ExecuteAsync_TaskNotDueYet_DoesNotClaimNorExecute()
    {
        _task.LastStartUtc = DateTime.UtcNow;

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.GetTaskByName)));
        await Task.Delay(200);
        cts.Cancel();

        _scheduleTaskServiceMock.Verify(s => s.TryClaimTaskRun(It.IsAny<string>(), It.IsAny<DateTime?>(),
            It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
        _scheduleTaskMock.Verify(t => t.Execute(It.IsAny<CancellationToken>()), Times.Never);
        _scheduleTaskServiceMock.Verify(s => s.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
        //the task is still resolved, so its global settings are read ahead - the container cannot wait for a query
        _settingServiceMock.Verify(s => s.LoadStoreSettings(""), Times.AtLeastOnce);
    }

    [TestMethod]
    public async Task ExecuteAsync_TaskLeasedByOtherMachine_DoesNotExecute()
    {
        _task.LeasedByMachineName = "other-machine";

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.GetTaskByName)));
        await Task.Delay(200);
        cts.Cancel();

        _scheduleTaskMock.Verify(t => t.Execute(It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task ExecuteAsync_UnexpectedExceptionInLoop_LogsError()
    {
        _scheduleTaskServiceMock.Setup(s => s.GetTaskByName(TaskName))
            .ThrowsAsync(new InvalidOperationException("transient failure"));

        var loggerMock = new Mock<ILogger<BackgroundServiceTask>>();
        var services = new ServiceCollection();
        services.AddSingleton(_scheduleTaskServiceMock.Object);
        services.AddKeyedSingleton(TaskName, _scheduleTaskMock.Object);
        services.AddSingleton(_settingServiceMock.Object);
        services.AddSingleton(Mock.Of<IContextAccessor>());
        services.AddSingleton(Mock.Of<IStoreContextSetter>());
        services.AddSingleton(Mock.Of<IWorkContextSetter>());
        services.AddSingleton(loggerMock.Object);
        var serviceProvider = services.BuildServiceProvider();

        var service = new BackgroundServiceTask(TaskName, serviceProvider);
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => loggerMock.Invocations.Any(i => i.Method.Name == "Log"));
        cts.Cancel();

        //the failure must be logged, not swallowed silently
        loggerMock.Verify(l => l.Log(
            LogLevel.Error,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.Is<Exception>(e => e is InvalidOperationException),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    [TestMethod]
    public async Task ExecuteAsync_LeaseLostDuringRun_CancelsTheRunningTask()
    {
        _task.StopOnError = true;
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        //another instance took the task over after the lease ran out
        _scheduleTaskServiceMock.Setup(s => s.RenewTaskLease(_task.Id, It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync(false);
        var taskCancelled = false;
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken cancellationToken) => {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    taskCancelled = true;
                    throw;
                }
            });

        var service = new BackgroundServiceTask(TaskName, _serviceProvider, TimeSpan.FromMilliseconds(20));
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        Assert.IsTrue(taskCancelled);
        //a lost lease is not a task error - even a StopOnError task stays enabled
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, It.IsAny<string>(), false,
            It.IsAny<DateTime>(), false), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_RenewalsKeepFailing_CancelsTheRunBeforeTheLeaseRunsOut()
    {
        DateTime? leasedUntilUtc = null;
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .Callback<string, DateTime?, DateTime, DateTime, string>((_, _, _, until, _) => leasedUntilUtc = until)
            .ReturnsAsync(true);
        _scheduleTaskServiceMock.Setup(s => s.RenewTaskLease(_task.Id, It.IsAny<string>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new TimeoutException("database unavailable"));
        DateTime? cancelledUtc = null;
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken cancellationToken) => {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    cancelledUtc = DateTime.UtcNow;
                    throw;
                }
            });

        //the run stops at the latest one renewal interval before the lease runs out, so a renewal timer that
        //comes late on a busy machine still finds the lease held
        var service = new BackgroundServiceTask(TaskName, _serviceProvider, TimeSpan.FromMilliseconds(500),
            TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        await WaitFor(() => _scheduleTaskServiceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)));
        cts.Cancel();

        //once the lease runs out another instance may claim the task - this run must be stopped by then
        Assert.IsNotNull(cancelledUtc);
        Assert.IsTrue(cancelledUtc < leasedUntilUtc, $"cancelled at {cancelledUtc:O}, lease until {leasedUntilUtc:O}");
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, It.IsAny<string>(), false,
            It.IsAny<DateTime>(), false), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_ApplicationStopping_CancelsTheRunningTask()
    {
        _task.StopOnError = true;
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        var started = false;
        var taskCancelled = false;
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken cancellationToken) => {
                started = true;
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    taskCancelled = true;
                    throw;
                }
            });

        var service = new BackgroundServiceTask(TaskName, _serviceProvider);
        await service.StartAsync(CancellationToken.None);
        await WaitFor(() => started);

        await service.StopAsync(CancellationToken.None);

        Assert.IsTrue(taskCancelled);
        //the lease is released on the way out, so another instance need not wait for it to run out,
        //and a shutdown is not a task error - even a StopOnError task stays enabled
        _scheduleTaskServiceMock.Verify(s => s.CompleteTaskRun(_task.Id, It.IsAny<string>(), false,
            It.IsAny<DateTime>(), false), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_TaskSucceeds_RecordsSpanAndDuration()
    {
        var (spans, measurements) = await RunOnce("telemetry-success", _ => Task.CompletedTask);

        var span = spans.Single();
        Assert.AreEqual("schedule_task telemetry-success", span.OperationName);
        Assert.AreEqual(ActivityStatusCode.Unset, span.Status);
        Assert.AreEqual("store-1", span.GetTagItem("grandnode.store.id"));
        Assert.AreEqual("success", span.GetTagItem("grandnode.schedule_task.outcome"));
        Assert.AreEqual("success", measurements.Single().Tags["grandnode.schedule_task.outcome"]);
        Assert.IsTrue(measurements.Single().Value >= 0);
    }

    [TestMethod]
    public async Task ExecuteAsync_TaskFails_MarksSpanAsErrorWithTheException()
    {
        var (spans, measurements) = await RunOnce("telemetry-error",
            _ => Task.FromException(new InvalidOperationException("task failure")));

        var span = spans.Single();
        Assert.AreEqual(ActivityStatusCode.Error, span.Status);
        Assert.AreEqual("exception", span.Events.Single().Name);
        Assert.AreEqual("error", measurements.Single().Tags["grandnode.schedule_task.outcome"]);
    }

    [TestMethod]
    public async Task ExecuteAsync_LeaseLost_RecordsTheRunAsStopped()
    {
        _scheduleTaskServiceMock.Setup(s => s.RenewTaskLease(_task.Id, It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync(false);

        var (spans, measurements) = await RunOnce("telemetry-stopped",
            cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));

        Assert.AreEqual(ActivityStatusCode.Unset, spans.Single().Status);
        Assert.AreEqual("stopped", measurements.Single().Tags["grandnode.schedule_task.outcome"]);
    }

    //a task name of its own: listeners are process-wide, and other tests run tasks too
    private async Task<(List<Activity> Spans, List<(double Value, Dictionary<string, object?> Tags)> Measurements)>
        RunOnce(string taskName, Func<CancellationToken, Task> execute)
    {
        _task.ScheduleTaskName = taskName;
        _task.StoreId = "store-1";
        _scheduleTaskServiceMock.Setup(s => s.GetTaskByName(taskName)).ReturnsAsync(_task);
        _scheduleTaskServiceMock.Setup(s => s.TryClaimTaskRun(_task.Id, It.IsAny<DateTime?>(),
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        _scheduleTaskMock.Setup(t => t.Execute(It.IsAny<CancellationToken>())).Returns(execute);

        var spans = new List<Activity>();
        using var listener = new ActivityListener {
            ShouldListenTo = source => source.Name == GrandDiagnostics.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => {
                if (Equals(activity.GetTagItem("grandnode.schedule_task.name"), taskName))
                    spans.Add(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);
        using var measurements = new MeasurementCapture();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_scheduleTaskServiceMock.Object);
        services.AddKeyedSingleton(taskName, _scheduleTaskMock.Object);
        services.AddSingleton(_settingServiceMock.Object);
        services.AddSingleton(Mock.Of<IContextAccessor>());
        services.AddSingleton(_serviceProvider.GetRequiredService<IStoreContextSetter>());
        services.AddSingleton(_serviceProvider.GetRequiredService<IWorkContextSetter>());

        var service = new BackgroundServiceTask(taskName, services.BuildServiceProvider(), TimeSpan.FromMilliseconds(20));
        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);

        //the span ends after the run is completed
        await WaitFor(() => spans.Count > 0);
        cts.Cancel();

        return (spans, measurements.Of("grandnode.schedule_task.duration", "grandnode.schedule_task.name", taskName));
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 300; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }

        Assert.Fail("Condition was not met within the timeout");
    }
}

/// <summary>
/// Pure unit tests for the scheduling decision - no timers, no DI, no BackgroundService
/// lifecycle. This is what actually proves REL-001 is fixed: every branch resolves to a
/// delay-and-retry, none of them can signal "stop the loop".
/// </summary>
[TestClass]
public class BackgroundServiceTaskDecideTests
{
    private static readonly DateTime UtcNow = new(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);
    private const string MachineName = "this-machine";

    private static ScheduleTask NewTask(bool enabled = true, string? leasedBy = null,
        int timeInterval = 60, DateTime? lastStartUtc = null)
    {
        return new ScheduleTask {
            Id = "1",
            Enabled = enabled,
            LeasedByMachineName = leasedBy,
            TimeInterval = timeInterval,
            LastStartUtc = lastStartUtc
        };
    }

    [TestMethod]
    public void Decide_TaskNotSeededYet_ReturnsRetryInOneMinute()
    {
        var decision = Decide(null, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.Retry, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(1), decision.Delay);
    }

    [TestMethod]
    public void Decide_TaskDisabled_ReturnsRetryAfterOwnInterval()
    {
        var task = NewTask(enabled: false, timeInterval: 15);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.Retry, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(15), decision.Delay);
    }

    [TestMethod]
    public void Decide_TaskLeasedByAnotherMachine_ReturnsRetryAfterOwnInterval()
    {
        var task = NewTask(leasedBy: "other-machine", timeInterval: 15);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.Retry, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(15), decision.Delay);
    }

    [TestMethod]
    public void Decide_TaskLeasedByOwnMachine_IsEligible()
    {
        var task = NewTask(leasedBy: MachineName);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
    }

    [TestMethod]
    public void Decide_EnabledAndNeverRunBefore_ReturnsRunNow()
    {
        var task = NewTask(timeInterval: 30);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(30), decision.Delay);
    }

    [TestMethod]
    public void Decide_EnabledAndIntervalElapsed_ReturnsRunNow()
    {
        var task = NewTask(timeInterval: 30, lastStartUtc: UtcNow.AddMinutes(-31));

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(30), decision.Delay);
    }

    [TestMethod]
    public void Decide_EnabledButNotDueYet_ReturnsWaitForExactRemainingTime()
    {
        //10.5 minutes elapsed of a 30-minute interval -> 19.5 minutes remain
        var task = NewTask(timeInterval: 30, lastStartUtc: UtcNow.AddSeconds(-(10 * 60 + 30)));

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.WaitForNextRun, decision.Action);
        Assert.AreEqual(TimeSpan.FromSeconds(19 * 60 + 30), decision.Delay);
    }

    [TestMethod]
    public void Decide_LessThanAMinuteBeforeNextRun_WaitsTheRemainingSecondsNotZero()
    {
        //truncating to whole minutes gave 0 here - the loop then re-read the task without any delay
        var task = NewTask(timeInterval: 30, lastStartUtc: UtcNow.AddSeconds(-(29 * 60 + 20)));

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.WaitForNextRun, decision.Action);
        Assert.AreEqual(TimeSpan.FromSeconds(40), decision.Delay);
    }

    [TestMethod]
    public void Decide_PinnedToConfiguredInstanceName_IsEligible()
    {
        //container hostnames change on every deployment - the configured name does not
        var task = NewTask(leasedBy: "worker");

        var decision = Decide(task, "grandnode-7f9c4b-x2kq", "worker", UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
    }

    [TestMethod]
    public void Decide_PinnedToMachineName_IgnoresCase()
    {
        var task = NewTask(leasedBy: "THIS-MACHINE");

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
    }

    [TestMethod]
    public void Decide_PinnedToAnotherInstanceName_ReturnsRetry()
    {
        var task = NewTask(leasedBy: "worker", timeInterval: 15);

        var decision = Decide(task, MachineName, "web", UtcNow);

        Assert.AreEqual(ScheduleAction.Retry, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(15), decision.Delay);
    }

    [TestMethod]
    public void Decide_DueButPreviousRunStillLeased_RetriesWhenLeaseRunsOut()
    {
        var task = NewTask(timeInterval: 1, lastStartUtc: UtcNow.AddMinutes(-3));
        task.LeasedUntilUtc = UtcNow.AddMinutes(2);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.Retry, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(2), decision.Delay);
    }

    [TestMethod]
    public void Decide_DueAndPreviousLeaseRanOut_ReturnsRunNow()
    {
        var task = NewTask(timeInterval: 1, lastStartUtc: UtcNow.AddMinutes(-10));
        task.LeasedUntilUtc = UtcNow.AddMinutes(-4);

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.RunNow, decision.Action);
    }

    [TestMethod]
    public void Decide_DatesReadAsLocalTime_AreComparedInUtc()
    {
        //LiteDB returns dates as local time - the same instants as the UTC ones
        var task = NewTask(timeInterval: 30, lastStartUtc: UtcNow.AddMinutes(-10).ToLocalTime());

        var decision = Decide(task, MachineName, null, UtcNow);

        Assert.AreEqual(ScheduleAction.WaitForNextRun, decision.Action);
        Assert.AreEqual(TimeSpan.FromMinutes(20), decision.Delay);
    }
}
