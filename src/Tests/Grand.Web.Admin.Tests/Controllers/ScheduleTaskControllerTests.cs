using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Web.Admin.Controllers;
using Grand.Domain.Permissions;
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

    public ScheduleTaskControllerTests()
    {
        var scheduleTaskService = new Mock<IScheduleTaskService>();
        scheduleTaskService.Setup(x => x.GetTaskById("t1"))
            .ReturnsAsync(new ScheduleTask { Id = "t1", ScheduleTaskName = "SendEmails" });
        scheduleTaskService.Setup(x => x.GetTaskById("t2"))
            .ReturnsAsync(new ScheduleTask { Id = "t2", ScheduleTaskName = "RemovedPluginTask" });
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns("Done");

        _controller = new ScheduleTaskController(scheduleTaskService.Object, translationService.Object,
            Mock.Of<IDateTimeService>(), Mock.Of<IStoreService>(), Mock.Of<IHostApplicationLifetime>(),
            _logger.Object);

        var services = new ServiceCollection();
        services.AddKeyedSingleton("SendEmails", _task.Object);
        var urlHelperFactory = new Mock<IUrlHelperFactory>();
        urlHelperFactory.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(Mock.Of<IUrlHelper>());
        services.AddSingleton(urlHelperFactory.Object);
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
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
}
