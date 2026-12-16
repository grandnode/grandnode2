using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Courses;

namespace Grand.Web.AdminShared.Validators.Course;

public class CourseValidator : BaseGrandValidator<CourseModel>
{
    public CourseValidator(
        IEnumerable<IValidatorConsumer<CourseModel>> validators,
        ITranslationService translationService,
        IProductService productService,
        IProductCourseService productCourseService,
        IPictureService pictureService,
        ICourseService courseService)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Courses.Course.Fields.Name.Required"));
        RuleFor(x => x.ProductId).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.ProductId))
            {
                var product = await productService.GetProductById(x.ProductId);
                if (product == null)
                    return false;
            }

            if (!string.IsNullOrEmpty(x.ProductId) && !string.IsNullOrEmpty(x.Id))
            {
                var course = await productCourseService.GetCourseByProductId(x.ProductId);
                if (course != null && course.Id != x.Id)
                    return false;
            }

            if (!string.IsNullOrEmpty(x.ProductId) && string.IsNullOrEmpty(x.Id))
            {
                var course = await productCourseService.GetCourseByProductId(x.ProductId);
                if (course != null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Admin.Courses.Course.Fields.ProductId.Assigned"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            var course = await courseService.GetById(x.Id);
            return await pictureService.MayUsePicture(pictureId, course?.PictureId, Reference.Course, x.Id);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}