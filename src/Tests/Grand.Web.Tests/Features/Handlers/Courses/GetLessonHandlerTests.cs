using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Mediator;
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
    private readonly Mock<ICourseActionService> _courseActionService = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly GetLessonHandler _handler;

    public GetLessonHandlerTests()
    {
        var outline = new CourseModel {
            Level = "Beginner",
            TotalLessons = 3,
            CompletedLessons = 1,
            Subjects = { new CourseModel.Subject { Id = "s1", Name = "Basics" } },
            Lessons = {
                new CourseModel.Lesson { Id = "l1", SubjectId = "s1", Approved = true },
                new CourseModel.Lesson { Id = "l2", SubjectId = "s1" },
                new CourseModel.Lesson { Id = "l3", SubjectId = "s1" }
            }
        };
        _mediator.Setup(x => x.Send(It.IsAny<GetCourse>(), It.IsAny<CancellationToken>())).ReturnsAsync(outline);

        _handler = new GetLessonHandler(_courseActionService.Object, new Mock<IPictureService>().Object,
            _mediator.Object);
    }

    private Task<LessonModel> Handle(string lessonId)
    {
        return _handler.Handle(new GetLesson {
            Course = new Course { Id = "course1", Name = "course" },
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
    }

    [TestMethod]
    public async Task Outline_AskedWithoutPictures_CompletionFromIt()
    {
        var model = await Handle("l1");

        Assert.IsTrue(model.Approved);
        _mediator.Verify(x => x.Send(It.Is<GetCourse>(c => c.OutlineOnly), It.IsAny<CancellationToken>()), Times.Once);
        _courseActionService.Verify(x => x.CustomerLessonCompleted(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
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
        _courseActionService.Verify(x => x.CustomerLessonCompleted("c1", "unpublished"), Times.Once);
        Assert.IsNull(model.PreviousLesson);
        Assert.IsNull(model.NextLesson);
    }
}
