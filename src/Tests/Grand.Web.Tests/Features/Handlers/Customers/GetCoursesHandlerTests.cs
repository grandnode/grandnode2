using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Web.Features.Handlers.Customers;
using Grand.Web.Features.Models.Customers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Customers;

/// <summary>
///     My courses shows each course with the same progress as its course page
/// </summary>
[TestClass]
public class GetCoursesHandlerTests
{
    private readonly Mock<ICourseActionService> _actions = new();
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Mock<ICourseLessonService> _lessons = new();
    private readonly GetCoursesHandler _handler;

    public GetCoursesHandlerTests()
    {
        var courseService = new Mock<ICourseService>();
        courseService.Setup(x => x.GetByCustomer(_customer, "s1")).ReturnsAsync(new List<Course> {
            new() { Id = "started", Name = "Started", SeName = "started" },
            new() { Id = "done", Name = "Done", SeName = "done" },
            new() { Id = "empty", Name = "Empty", SeName = "empty" }
        });
        Course("started", ["l1", "l2"], ["l1"], "draft");
        Course("done", ["l3"], ["l3"]);
        Course("empty", [], []);

        _handler = new GetCoursesHandler(courseService.Object, new Mock<ICourseLevelService>().Object,
            _lessons.Object, _actions.Object, new Mock<IPictureService>().Object, new MediaSettings());
    }

    private void Course(string courseId, string[] lessons, string[] completed, string? unpublished = null)
    {
        var all = lessons.Select(id => new CourseLesson { Id = id, Name = id, CourseId = courseId, Published = true })
            .ToList();
        if (unpublished != null)
            all.Add(new CourseLesson { Id = unpublished, Name = unpublished, CourseId = courseId });
        _lessons.Setup(x => x.GetByCourseId(courseId)).ReturnsAsync(all);
        _actions.Setup(x => x.GetCompletedLessonIds("c1", courseId)).ReturnsAsync(completed.ToList());
    }

    [TestMethod]
    public async Task Courses_ProgressOfPublishedLessons()
    {
        var model = await _handler.Handle(new GetCourses {
            Customer = _customer, Store = new Domain.Stores.Store { Id = "s1" }, Language = new Language { Id = "en" }
        }, CancellationToken.None);

        var started = model.CourseList.Single(x => x.Id == "started");
        Assert.AreEqual(2, started.TotalLessons);
        Assert.AreEqual(1, started.CompletedLessons);
        Assert.IsFalse(started.Approved);
        Assert.IsTrue(model.CourseList.Single(x => x.Id == "done").Approved);
        //a course without lessons is not completed
        Assert.IsFalse(model.CourseList.Single(x => x.Id == "empty").Approved);
    }
}
