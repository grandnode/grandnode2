using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Infrastructure;
using Grand.Web.Admin.Controllers;
using Grand.Domain.Permissions;
using Grand.Web.Common.Infrastructure;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authorization;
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

    public ScheduleTaskControllerTests()
    {
        var scheduleTaskService = _scheduleTaskService;
        scheduleTaskService.Setup(x => x.GetTaskById("t1"))
            .ReturnsAsync(new ScheduleTask { Id = "t1", ScheduleTaskName = "SendEmails" });
        scheduleTaskService.Setup(x => x.GetTaskById("t2"))
            .ReturnsAsync(new ScheduleTask { Id = "t2", ScheduleTaskName = "RemovedPluginTask" });
        //the run is claimed by default; a test takes it away to stand for a run already going on
        scheduleTaskService.Setup(x => x.TryClaimTaskRun(It.IsAny<string>(), It.IsAny<DateTime?>(),
            It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>())).ReturnsAsync(true);
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns("Done");

        var services = new ServiceCollection();
        services.AddKeyedSingleton("SendEmails", _task.Object);
        services.AddSingleton(scheduleTaskService.Object);
        services.AddSingleton(Mock.Of<IContextAccessor>());
        var storeContextSetter = new Mock<IStoreContextSetter>();
        storeContextSetter.Setup(x => x.InitializeStoreContext(It.IsAny<string>())).ReturnsAsync(Mock.Of<IStoreContext>());
        services.AddSingleton(storeContextSetter.Object);
        var workContextSetter = new Mock<IWorkContextSetter>();
        workContextSetter.Setup(x => x.InitializeWorkContext(It.IsAny<string>())).ReturnsAsync(Mock.Of<IWorkContext>());
        services.AddSingleton(workContextSetter.Object);
        var urlHelperFactory = new Mock<IUrlHelperFactory>();
        urlHelperFactory.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(Mock.Of<IUrlHelper>());
        services.AddSingleton(urlHelperFactory.Object);
        var provider = services.BuildServiceProvider();
        _controller = new ScheduleTaskController(scheduleTaskService.Object, translationService.Object,
            Mock.Of<IDateTimeService>(), Mock.Of<IStoreService>(), Mock.Of<IHostApplicationLifetime>(),
            _logger.Object, new ScheduleTaskRunner(provider));
        var httpContext = new DefaultHttpContext { RequestServices = provider };
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
    }

    [TestMethod]
    public async Task RunNow_TaskFails_LogsTheExceptionWithTheTaskName_AndReportsNoSuccess()
    {
        var exception = new InvalidOperationException("smtp down");
        _task.Setup(x => x.Execute(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

        await _controller.RunNow("t1");

        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("SendEmails")), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        Assert.IsNull(_controller.TempData["grand.notifications.Success"]);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Error"]);
    }

    [TestMethod]
    public void RunNow_NeedsTheEditPermissionAndAPost()
    {
        var method = typeof(ScheduleTaskController).GetMethod(nameof(ScheduleTaskController.RunNow));
        Assert.IsNotNull(method);
        var permission = Assert.IsInstanceOfType<PermissionAuthorizeActionAttribute>(
            Attribute.GetCustomAttribute(method, typeof(PermissionAuthorizeActionAttribute)));
        Assert.AreEqual(PermissionActionName.Edit, permission.PermissionAction);
        Assert.IsTrue(method.IsDefined(typeof(HttpPostAttribute), false));
    }

    [TestMethod]
    public async Task RunNow_TaskNotRegistered_LogsItWithTheTaskName_AndReportsAnError()
    {
        //a task left in the database by a plugin that was removed
        await _controller.RunNow("t2");

        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("RemovedPluginTask")), null,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Error"]);
    }

    [TestMethod]
    public async Task RunNow_Succeeds_RecordsOnlyTheRunsResult()
    {
        await _controller.RunNow("t1");

        _task.Verify(x => x.Execute(It.IsAny<CancellationToken>()), Times.Once);
        //the result alone, so an edit of the task saved during the run stays; a manual run never disables it
        _scheduleTaskService.Verify(x => x.CompleteTaskRun("t1", It.IsAny<string>(), true, It.IsAny<DateTime>(), false),
            Times.Once);
        _scheduleTaskService.Verify(x => x.UpdateTask(It.IsAny<ScheduleTask>()), Times.Never);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Success"]);
    }

    [TestMethod]
    public async Task RunNow_AnotherRunHoldsTheTask_DoesNotRunIt()
    {
        //a scheduled run, here or on another instance, holds the claim
        _scheduleTaskService.Setup(x => x.TryClaimTaskRun(It.IsAny<string>(), It.IsAny<DateTime?>(),
            It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>())).ReturnsAsync(false);

        await _controller.RunNow("t1");

        _task.Verify(x => x.Execute(It.IsAny<CancellationToken>()), Times.Never);
        _scheduleTaskService.Verify(x => x.CompleteTaskRun(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<DateTime>(), It.IsAny<bool>()), Times.Never);
        Assert.IsNotNull(_controller.TempData["grand.notifications.Warning"]);
        Assert.IsNull(_controller.TempData["grand.notifications.Success"]);
    }
}
