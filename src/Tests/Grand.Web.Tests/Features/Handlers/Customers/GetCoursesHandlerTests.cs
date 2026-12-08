using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Web.Features.Handlers.Customers;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Customers;

/// <summary>
///     My courses shows each course with the same progress as its course page
/// </summary>
[TestClass]
public class GetCoursesHandlerTests
{
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Mock<ICourseOutlineService> _outlineService = new();
    private readonly GetCoursesHandler _handler;

    public GetCoursesHandlerTests()
    {
        var courseService = new Mock<ICourseService>();
        courseService.Setup(x => x.GetByCustomer(_customer, "s1")).ReturnsAsync(new List<Course> {
            new() { Id = "started", Name = "Started", SeName = "started" },
            new() { Id = "done", Name = "Done", SeName = "done" },
            new() { Id = "empty", Name = "Empty", SeName = "empty" }
        });
        Outline("started", ["l1", "l2"], ["l1"]);
        Outline("done", ["l3"], ["l3"]);
        Outline("empty", [], []);

        _handler = new GetCoursesHandler(courseService.Object, new Mock<ICourseLevelService>().Object,
            _outlineService.Object, new Mock<IPictureService>().Object, new MediaSettings());
    }

    private void Outline(string courseId, string[] lessons, string[] completed)
    {
        _outlineService.Setup(x => x.GetOutline(It.Is<Course>(c => c.Id == courseId), _customer)).ReturnsAsync(
            new CourseOutline([], lessons.Select(id => new CourseLesson { Id = id, Name = id, CourseId = courseId })
                .ToList(), completed.ToHashSet()));
    }

    [TestMethod]
    public async Task Courses_ProgressFromTheOutline()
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
