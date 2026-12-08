using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Web.Features.Handlers.Courses;
using Grand.Web.Features.Models.Courses;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Courses;

/// <summary>
///     The course page lists the published lessons in reading order and shows how far the customer has got
/// </summary>
[TestClass]
public class GetCourseHandlerTests
{
    private readonly Course _course = new() { Id = "course1", Name = "course" };
    private readonly List<string> _completed = [];
    private readonly List<CourseLesson> _lessons = [];
    private readonly Mock<IPictureService> _pictureService = new();
    private readonly GetCourseHandler _handler;

    public GetCourseHandlerTests()
    {
        var subjects = new Mock<ICourseSubjectService>();
        subjects.Setup(x => x.GetByCourseId("course1")).ReturnsAsync(new List<CourseSubject> {
            new() { Id = "first", Name = "First", CourseId = "course1", DisplayOrder = 0 },
            new() { Id = "second", Name = "Second", CourseId = "course1", DisplayOrder = 1 }
        });
        var lessons = new Mock<ICourseLessonService>();
        lessons.Setup(x => x.GetByCourseId("course1")).ReturnsAsync(_lessons);
        var actions = new Mock<ICourseActionService>();
        actions.Setup(x => x.GetCompletedLessonIds("c1", "course1")).ReturnsAsync(_completed);

        _handler = new GetCourseHandler(new Mock<ICourseLevelService>().Object, subjects.Object, lessons.Object,
            actions.Object, _pictureService.Object, new MediaSettings());
    }

    private void AddLesson(string id, string subjectId, int displayOrder, bool published = true)
    {
        _lessons.Add(new CourseLesson {
            Id = id, Name = id, CourseId = "course1", SubjectId = subjectId, DisplayOrder = displayOrder,
            Published = published
        });
    }

    private Task<Web.Models.Course.CourseModel> Handle(bool outlineOnly = false)
    {
        return _handler.Handle(new GetCourse {
            Course = _course, Customer = new Customer { Id = "c1" }, Language = new Language { Id = "en" },
            OutlineOnly = outlineOnly
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Lessons_BySubjectThenOrder_OrphansLast_UnpublishedLeftOut()
    {
        AddLesson("orphan", "deleted-subject", 0);
        AddLesson("second-1", "second", 1);
        AddLesson("first-2", "first", 2);
        AddLesson("first-1", "first", 1);
        AddLesson("hidden", "first", 0, false);

        var model = await Handle();

        CollectionAssert.AreEqual(new[] { "first-1", "first-2", "second-1", "orphan" },
            model.Lessons.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task Lessons_SameDisplayOrder_ByName()
    {
        AddLesson("b", "first", 0);
        AddLesson("c", "first", 0);
        AddLesson("a", "first", 0);

        var model = await Handle();

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, model.Lessons.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task OutlineOnly_NoPictures()
    {
        _course.PictureId = "p1";
        AddLesson("l1", "first", 1);

        await Handle(true);

        _pictureService.Verify(x => x.GetPictureUrl(It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<bool>(),
            It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task Progress_ContinuesFromFirstLessonNotCompleted()
    {
        AddLesson("l1", "first", 1);
        AddLesson("l2", "first", 2);
        AddLesson("l3", "second", 1);
        _completed.AddRange(["l1", "l3"]);

        var model = await Handle();

        Assert.AreEqual(3, model.TotalLessons);
        Assert.AreEqual(2, model.CompletedLessons);
        Assert.IsFalse(model.Approved);
        Assert.AreEqual("l2", model.ContinueLessonId);
    }

    [TestMethod]
    public async Task Progress_AllCompleted_ApprovedAndBackToFirstLesson()
    {
        AddLesson("l1", "first", 1);
        AddLesson("orphan", "deleted-subject", 0);
        _completed.AddRange(["l1", "orphan"]);

        var model = await Handle();

        Assert.IsTrue(model.Approved);
        Assert.AreEqual("l1", model.ContinueLessonId);
    }

    [TestMethod]
    public async Task Progress_NoLessons_NotApproved()
    {
        var model = await Handle();

        Assert.IsFalse(model.Approved);
        Assert.IsNull(model.ContinueLessonId);
    }
}
