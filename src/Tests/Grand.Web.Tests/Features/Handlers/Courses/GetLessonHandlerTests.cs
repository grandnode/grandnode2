using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Web.Features.Handlers.Courses;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Courses;

/// <summary>
///     A lesson knows its place in the course outline: its number and the lessons before and after it
/// </summary>
[TestClass]
public class GetLessonHandlerTests
{
    private readonly Course _course = new() { Id = "course1", Name = "course", LevelId = "level1" };
    private readonly GetLessonHandler _handler;

    public GetLessonHandlerTests()
    {
        var subjects = new Mock<ICourseSubjectService>();
        subjects.Setup(x => x.GetByCourseId("course1")).ReturnsAsync(new List<CourseSubject> {
            new() { Id = "s1", Name = "Basics", CourseId = "course1" }
        });
        var lessons = new Mock<ICourseLessonService>();
        lessons.Setup(x => x.GetPublishedInReadingOrder("course1"))
            .ReturnsAsync(new List<CourseLesson> { Lesson("l1"), Lesson("l2"), Lesson("l3") });
        var actions = new Mock<ICourseActionService>();
        actions.Setup(x => x.GetCompletedLessonIds("c1", "course1")).ReturnsAsync(["l1"]);
        var levels = new Mock<ICourseLevelService>();
        levels.Setup(x => x.GetById("level1")).ReturnsAsync(new CourseLevel { Id = "level1", Name = "Beginner" });

        _handler = new GetLessonHandler(levels.Object, subjects.Object, lessons.Object, actions.Object,
            new Mock<IPictureService>().Object);
    }

    private static CourseLesson Lesson(string id)
    {
        return new CourseLesson { Id = id, Name = id, CourseId = "course1", SubjectId = "s1", Published = true };
    }

    private Task<LessonModel> Handle(string lessonId)
    {
        return _handler.Handle(new GetLesson {
            Course = _course,
            Lesson = new CourseLesson { Id = lessonId, Name = lessonId, CourseId = "course1", SubjectId = "s1" },
            Customer = new Customer { Id = "c1" },
            Language = new Language { Id = "en" }
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task MiddleLesson_NumberPreviousAndNext()
    {
        var model = await Handle("l2");

        Assert.AreEqual(2, model.LessonNumber);
        Assert.AreEqual(3, model.LessonCount);
        Assert.AreEqual(1, model.CompletedLessons);
        Assert.AreEqual("l1", model.PreviousLesson?.Id);
        Assert.AreEqual("l3", model.NextLesson?.Id);
        Assert.AreEqual("Basics", model.SubjectName);
        Assert.AreEqual("Beginner", model.CourseLevel);
        Assert.IsFalse(model.Approved);
    }

    [TestMethod]
    public async Task CompletedLesson_Approved()
    {
        var model = await Handle("l1");

        Assert.IsTrue(model.Approved);
        Assert.IsTrue(model.Lessons[0].Approved);
    }

    [TestMethod]
    public async Task FirstAndLastLesson_NoPreviousOrNext()
    {
        Assert.IsNull((await Handle("l1")).PreviousLesson);
        Assert.IsNull((await Handle("l3")).NextLesson);
    }

    [TestMethod]
    public async Task LessonOutsideOutline_NoPosition()
    {
        //an unpublished lesson previewed by a course manager
        var model = await Handle("unpublished");

        Assert.AreEqual(0, model.LessonNumber);
        Assert.IsNull(model.PreviousLesson);
        Assert.IsNull(model.NextLesson);
    }
}
