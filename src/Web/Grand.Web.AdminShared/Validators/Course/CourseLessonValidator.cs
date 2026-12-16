using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Courses;

namespace Grand.Web.AdminShared.Validators.Course;

public class CourseLessonValidator : BaseGrandValidator<CourseLessonModel>
{
    public CourseLessonValidator(
        IEnumerable<IValidatorConsumer<CourseLessonModel>> validators,
        ITranslationService translationService,
        IPictureService pictureService,
        ICourseLessonService courseLessonService)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Courses.Course.Lesson.Fields.Name.Required"));
        RuleFor(x => x.CourseId).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Courses.Course.Lesson.Fields.CourseId.Required"));
        RuleFor(x => x.SubjectId).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Courses.Course.Lesson.Fields.SubjectId.Required"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            //a lesson's picture is uploaded for its course
            var lesson = await courseLessonService.GetById(x.Id);
            return await pictureService.MayUsePicture(pictureId, lesson?.PictureId, Reference.Course,
                lesson?.CourseId ?? x.CourseId);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}