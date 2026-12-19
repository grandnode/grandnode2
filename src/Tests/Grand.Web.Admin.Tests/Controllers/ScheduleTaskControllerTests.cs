using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Web.Admin.Controllers;
using Grand.Web.Common.Infrastructure;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class ScheduleTaskControllerTests
{
    private readonly ScheduleTaskController _controller;
    private readonly Mock<ILogger<ScheduleTaskController>> _logger = new();
    private readonly Mock<IScheduleTask> _task = new();
    private readonly Mock<IScheduleTaskService> _scheduleTaskService = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly CancellationTokenSource _applicationStopping = new();
    private readonly DateTime _lastStartUtc = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    public ScheduleTaskControllerTests()
    {
        _scheduleTaskService.Setup(x => x.GetTaskById("t1"))
            .ReturnsAsync(new ScheduleTask { Id = "t1", ScheduleTaskName = "SendEmails", LastStartUtc = _lastStartUtc });
        _scheduleTaskService.Setup(x => x.TryClaimTaskRun("t1", It.IsAny<DateTime?>(), It.IsAny<DateTime>(),
                It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);
        var applicationLifetime = new Mock<IHostApplicationLifetime>();
        applicationLifetime.Setup(x => x.ApplicationStopping).Returns(_applicationStopping.Token);

        _controller = new ScheduleTaskController(_scheduleTaskService.Object, translationService.Object,
            Mock.Of<IDateTimeService>(), Mock.Of<IStoreService>(), applicationLifetime.Object,
            _logger.Object);

        var services = new ServiceCollection();
        services.AddKeyedSingleton("SendEmails", _task.Object);
        services.AddSingleton(_scheduleTaskService.Object);
        var urlHelperFactory = new Mock<IUrlHelperFactory>();
        urlHelperFactory.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(Mock.Of<IUrlHelper>());
        services.AddSingleton(urlHelperFactory.Object);
        var serviceProvider = services.BuildServiceProvider();
        _scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
        var httpContext = new DefaultHttpContext { RequestServices = serviceProvider };
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
    }

    [TestMethod]
    public async Task RunNow_TaskFails_LogsTheExceptionWithTheTaskName_AndReportsNoSuccess()
    {
        var exception = new InvalidOperationException("smtp down");
        _task.Setup(x => x.Execute(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

        await _controller.RunNow("t1", _scopeFactory);

        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("SendEmails")), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        Assert.IsNull(_controller.TempData["grand.notifications.Success"]);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Error"]);
        //a failed manual run still releases its lease, without disabling the task
        _scheduleTaskService.Verify(x => x.CompleteTaskRun("t1", It.IsAny<string>(), false, It.IsAny<DateTime>(),
            false), Times.Once);
    }

    [TestMethod]
    public async Task RunNow_RunStoppedByItsToken_ReportsStopped_NotAnError()
    {
        //the application stops (or the lease is lost) while the task runs, and the task honours its token
        _task.Setup(x => x.Execute(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken token) => {
                await _applicationStopping.CancelAsync();
                token.ThrowIfCancellationRequested();
            });

        await _controller.RunNow("t1", _scopeFactory);

        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
        Assert.IsNull(_controller.TempData["grand.notifications.Error"]);
        var warnings = Assert.IsInstanceOfType<List<string>>(_controller.TempData["grand.notifications.Warning"]);
        CollectionAssert.Contains(warnings, "Admin.System.ScheduleTasks.RunNow.Stopped");
        //the lease is still released, without disabling the task
        _scheduleTaskService.Verify(x => x.CompleteTaskRun("t1", It.IsAny<string>(), false, It.IsAny<DateTime>(),
            false), Times.Once);
    }

    [TestMethod]
    public async Task RunNow_LeaseHeldByAnotherRun_ReportsAlreadyRunning_AndDoesNotExecute()
    {
        //a scheduled run on this or another instance holds the lease
        _scheduleTaskService.Setup(x => x.TryClaimTaskRun("t1", It.IsAny<DateTime?>(), It.IsAny<DateTime>(),
                It.IsAny<DateTime>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        var result = await _controller.RunNow("t1", _scopeFactory);

        Assert.IsInstanceOfType<RedirectToActionResult>(result);
        _task.Verify(x => x.Execute(It.IsAny<CancellationToken>()), Times.Never);
        //the running instance's lease and result are left alone
        _scheduleTaskService.Verify(x => x.CompleteTaskRun(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>(), It.IsAny<DateTime>(), It.IsAny<bool>()), Times.Never);
        _scheduleTaskService.Verify(x => x.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
        Assert.IsNull(_controller.TempData["grand.notifications.Success"]);
        var errors = Assert.IsInstanceOfType<List<string>>(_controller.TempData["grand.notifications.Error"]);
        CollectionAssert.Contains(errors, "Admin.System.ScheduleTasks.RunNow.AlreadyRunning");
    }

    [TestMethod]
    public async Task RunNow_Claimed_ExecutesWhileHoldingTheLease_ThenCompletesTheRun()
    {
        DateTime? expectedLastStartUtc = null;
        DateTime claimedRunStartUtc = default, claimedLeasedUntilUtc = default;
        string? claimingInstanceId = null;
        _scheduleTaskService.Setup(x => x.TryClaimTaskRun("t1", It.IsAny<DateTime?>(), It.IsAny<DateTime>(),
                It.IsAny<DateTime>(), It.IsAny<string>()))
            .Callback((string _, DateTime? lastStartUtc, DateTime runStartUtc, DateTime leasedUntilUtc,
                string instanceId) => {
                expectedLastStartUtc = lastStartUtc;
                claimedRunStartUtc = runStartUtc;
                claimedLeasedUntilUtc = leasedUntilUtc;
                claimingInstanceId = instanceId;
            })
            .ReturnsAsync(true);
        var leaseHeldDuringRun = false;
        _task.Setup(x => x.Execute(It.IsAny<CancellationToken>()))
            .Callback(() => leaseHeldDuringRun = claimingInstanceId != null &&
                                                 !_scheduleTaskService.Invocations.Any(i =>
                                                     i.Method.Name == nameof(IScheduleTaskService.CompleteTaskRun)))
            .Returns(Task.CompletedTask);

        await _controller.RunNow("t1", _scopeFactory);

        //claimed against the value read, so a scheduled run starting at the same moment wins or loses cleanly
        Assert.AreEqual(_lastStartUtc, expectedLastStartUtc);
        Assert.AreEqual(ScheduleTaskLease.Duration, claimedLeasedUntilUtc - claimedRunStartUtc);
        Assert.IsTrue(leaseHeldDuringRun);
        _scheduleTaskService.Verify(x => x.CompleteTaskRun("t1", claimingInstanceId!, true, It.IsAny<DateTime>(),
            false), Times.Once);
        //only the result fields are written - not the whole entity, which would revert edits made during the run
        _scheduleTaskService.Verify(x => x.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Success"]);
    }

    [TestMethod]
    public void RunNow_IsPostOnly()
    {
        var method = typeof(ScheduleTaskController).GetMethod(nameof(ScheduleTaskController.RunNow));
        Assert.IsNotNull(method);
        Assert.IsTrue(method.IsDefined(typeof(HttpPostAttribute), false));
    }
}
