using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Domain.Courses;
using Grand.Infrastructure;
using Grand.Web.Admin.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

/// <summary>
///     A subject is deleted only when no lesson belongs to it, so no lesson is left out of the course
/// </summary>
[TestClass]
public class CourseControllerSubjectTests
{
    private readonly List<CourseLesson> _lessons = [];
    private readonly Mock<ICourseSubjectService> _subjectService = new();
    private readonly CourseSubject _subject = new() { Id = "s1", CourseId = "course1", Name = "Basics" };
    private readonly CourseController _controller;

    public CourseControllerSubjectTests()
    {
        _subjectService.Setup(x => x.GetById("s1")).ReturnsAsync(_subject);
        var lessonService = new Mock<ICourseLessonService>();
        lessonService.Setup(x => x.GetByCourseId("course1")).ReturnsAsync(_lessons);
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource("Admin.Courses.Course.Subject.HasLessons")).Returns("has lessons");

        _controller = new CourseController(translation.Object, new Mock<ICourseLevelService>().Object,
            new Mock<ICourseService>().Object, _subjectService.Object, lessonService.Object,
            new Mock<ICourseViewModelService>().Object, new Mock<IContextAccessor>().Object,
            new Mock<ILanguageService>().Object);
    }

    [TestMethod]
    public async Task SubjectDelete_WithLessons_ErrorAndKept()
    {
        _lessons.Add(new CourseLesson { Id = "l1", CourseId = "course1", SubjectId = "s1", Name = "lesson" });

        var result = await _controller.SubjectDelete("s1");

        var json = Assert.IsInstanceOfType<JsonResult>(result);
        Assert.AreEqual("has lessons", Assert.IsInstanceOfType<DataSourceResult>(json.Value).Errors);
        _subjectService.Verify(x => x.Delete(It.IsAny<CourseSubject>()), Times.Never);
    }

    [TestMethod]
    public async Task SubjectDelete_LessonsOfOtherSubjects_Deleted()
    {
        _lessons.Add(new CourseLesson { Id = "l1", CourseId = "course1", SubjectId = "s2", Name = "lesson" });

        await _controller.SubjectDelete("s1");

        _subjectService.Verify(x => x.Delete(_subject), Times.Once);
    }
}
