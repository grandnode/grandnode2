using Grand.Business.Common.Services.Security;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Media;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Commands.Models.Courses;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     A lesson, its files and its approval are open to the customers the course is open to, and only while the
///     lesson is published - an unpublished one is seen by a course manager alone
/// </summary>
[TestClass]
public class CourseControllerLessonTests
{
    private readonly Course _course = new() { Id = "course1", Name = "course", Published = true };
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly CourseLesson _lesson = new() {
        Id = "lesson1", Name = "lesson", CourseId = "course1", SubjectId = "s1", Published = true,
        VideoFile = "video1", AttachmentId = "missing"
    };

    private readonly Mock<IDownloadService> _downloadService = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly Download _video = new()
        { Id = "video1", ContentType = "video/webm", Filename = "intro", Extension = ".webm" };
    private Stream? _videoStream = new MemoryStream([1, 2, 3]);
    private readonly Mock<IPermissionService> _permissionService = new();
    private readonly CourseController _controller;

    public CourseControllerLessonTests()
    {
        var courseService = new Mock<ICourseService>();
        courseService.Setup(x => x.GetById("course1")).ReturnsAsync(_course);
        var lessonService = new Mock<ICourseLessonService>();
        lessonService.Setup(x => x.GetById("lesson1")).ReturnsAsync(_lesson);
        _downloadService.Setup(x => x.GetDownloadById("video1", false)).ReturnsAsync(_video);
        _downloadService.Setup(x => x.OpenDownloadStream(_video)).ReturnsAsync(() => _videoStream);

        _mediator.Setup(x => x.Send(It.IsAny<GetCheckOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _mediator.Setup(x => x.Send(It.IsAny<GetLesson>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LessonModel());

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(_customer);
        var store = new Mock<IStoreContext>();
        store.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(store.Object);

        _controller = new CourseController(_permissionService.Object, new AclService(new AccessControlConfig()),
            context.Object, new Mock<IGroupService>().Object, new Mock<ITranslationService>().Object,
            courseService.Object, lessonService.Object, _downloadService.Object, _mediator.Object,
            new CourseSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private void GrantManageCourses()
    {
        _permissionService.Setup(x => x.Authorize(StandardPermission.ManageCourses, _customer)).ReturnsAsync(true);
    }

    [TestMethod]
    public async Task Lesson_Published_View()
    {
        var result = await _controller.Lesson("lesson1");

        Assert.IsInstanceOfType<ViewResult>(result);
    }

    [TestMethod]
    public async Task Lesson_Unpublished_NotFound()
    {
        _lesson.Published = false;

        var result = await _controller.Lesson("lesson1");

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task Lesson_UnpublishedForCourseManager_View()
    {
        _lesson.Published = false;
        GrantManageCourses();

        var result = await _controller.Lesson("lesson1");

        Assert.IsInstanceOfType<ViewResult>(result);
    }

    [TestMethod]
    public async Task VideoFile_Unpublished_NotFound()
    {
        _lesson.Published = false;

        var result = await _controller.VideoFile("lesson1");

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task VideoFile_StreamedInlineWithRanges()
    {
        var result = await _controller.VideoFile("lesson1");

        var file = Assert.IsInstanceOfType<FileStreamResult>(result);
        Assert.AreSame(_videoStream, file.FileStream);
        Assert.IsTrue(file.EnableRangeProcessing);
        Assert.AreEqual("video/webm", file.ContentType);
        //a download name would send Content-Disposition: attachment
        Assert.IsTrue(string.IsNullOrEmpty(file.FileDownloadName));
        //the whole file is never read into memory
        _downloadService.Verify(x => x.GetDownloadById("video1"), Times.Never);
    }

    [TestMethod]
    public async Task VideoFile_StoredFileGone_NotFound()
    {
        _videoStream = null;

        var result = await _controller.VideoFile("lesson1");

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task VideoFile_KeptInTheDownloadRecord_ServedWithRanges()
    {
        _videoStream = null;
        _video.DownloadBinary = [1, 2, 3];

        var result = await _controller.VideoFile("lesson1");

        var file = Assert.IsInstanceOfType<FileContentResult>(result);
        Assert.IsTrue(file.EnableRangeProcessing);
    }

    [TestMethod]
    public async Task DownloadFile_NoDownloadRecord_NotFound()
    {
        var result = await _controller.DownloadFile("lesson1");

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task Approved_Published_LessonApproved()
    {
        var result = await _controller.Approved("lesson1");

        _mediator.Verify(x => x.Send(It.Is<CourseLessonApprovedCommand>(c =>
            c.Lesson == _lesson && c.Course == _course && c.Customer == _customer), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.AreEqual("{ result = True }", Assert.IsInstanceOfType<JsonResult>(result).Value?.ToString());
    }

    [TestMethod]
    public async Task Approved_Unpublished_NotApproved()
    {
        _lesson.Published = false;

        await _controller.Approved("lesson1");

        _mediator.Verify(x => x.Send(It.IsAny<CourseLessonApprovedCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
