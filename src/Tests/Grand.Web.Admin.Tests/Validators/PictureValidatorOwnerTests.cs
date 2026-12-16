using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Courses;
using Grand.Domain.Media;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Models.Courses;
using Grand.Web.AdminShared.Validators.Catalog;
using Grand.Web.AdminShared.Validators.Course;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class PictureValidatorOwnerTests
{
    private readonly Mock<IPictureService> _pictureService = new();
    private readonly Mock<ICategoryService> _categoryService = new();
    private readonly Mock<ICourseLessonService> _courseLessonService = new();
    private readonly ITranslationService _translationService;

    public PictureValidatorOwnerTests()
    {
        var translation = new Mock<ITranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns("message");
        _translationService = translation.Object;

        AddPicture("own", Reference.Category, "cat-1");
        AddPicture("foreign", Reference.Product, "product-1");
        AddPicture("imported");
        AddPicture("course-1-upload", Reference.Course, "course-1");
        AddPicture("course-2-upload", Reference.Course, "course-2");
        _categoryService.Setup(x => x.GetCategoryById("cat-1"))
            .ReturnsAsync(new Category { Id = "cat-1", PictureId = "imported" });
        _courseLessonService.Setup(x => x.GetById("lesson-1"))
            .ReturnsAsync(new CourseLesson { Id = "lesson-1", CourseId = "course-1" });
    }

    private void AddPicture(string id, Reference reference = Reference.None, string objectId = "") =>
        _pictureService.Setup(x => x.GetPictureById(id))
            .ReturnsAsync(new Picture { Id = id, Reference = reference, ObjectId = objectId });

    private async Task<bool> CategoryPictureRefused(string id, string pictureId)
    {
        var validator = new CategoryValidator([], _translationService, _pictureService.Object, _categoryService.Object);
        var result = await validator.ValidateAsync(new CategoryModel { Id = id, Name = "c", PictureId = pictureId });
        return result.Errors.Any(x => x.PropertyName == nameof(CategoryModel.PictureId));
    }

    private async Task<bool> LessonPictureRefused(string id, string courseId, string pictureId)
    {
        var validator = new CourseLessonValidator([], _translationService, _pictureService.Object,
            _courseLessonService.Object);
        var result = await validator.ValidateAsync(new CourseLessonModel {
            Id = id, Name = "l", CourseId = courseId, SubjectId = "s", PictureId = pictureId
        });
        return result.Errors.Any(x => x.PropertyName == nameof(CourseLessonModel.PictureId));
    }

    [TestMethod]
    [DataRow("own")]
    [DataRow("imported")]
    [DataRow("")]
    public async Task Category_OwnCurrentOrNoPicture_IsAccepted(string pictureId)
    {
        Assert.IsFalse(await CategoryPictureRefused("cat-1", pictureId));
    }

    [TestMethod]
    public async Task Category_PictureOfAnotherRecord_IsRefused()
    {
        Assert.IsTrue(await CategoryPictureRefused("cat-1", "foreign"));
    }

    [TestMethod]
    public async Task Category_NewCategoryWithAPicture_IsRefused()
    {
        Assert.IsTrue(await CategoryPictureRefused("", "imported"));
    }

    [TestMethod]
    public async Task Lesson_UploadForItsCourse_IsAccepted()
    {
        Assert.IsFalse(await LessonPictureRefused("", "course-1", "course-1-upload"));
        Assert.IsFalse(await LessonPictureRefused("lesson-1", "course-1", "course-1-upload"));
    }

    [TestMethod]
    public async Task Lesson_UploadForAnotherCourse_IsRefused()
    {
        //a saved lesson keeps the course it belongs to, whatever course id is posted
        Assert.IsTrue(await LessonPictureRefused("lesson-1", "course-2", "course-2-upload"));
    }
}
