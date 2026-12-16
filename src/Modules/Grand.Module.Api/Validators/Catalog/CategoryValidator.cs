using FluentValidation;
using Grand.Module.Api.Extensions;
using Grand.Module.Api.DTOs.Catalog;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.Validators.Catalog;

public class CategoryValidator : BaseGrandValidator<CategoryDto>
{
    public CategoryValidator(IEnumerable<IValidatorConsumer<CategoryDto>> validators,
        ITranslationService translationService,
        IContextAccessor contextAccessor, IPictureService pictureService, ICategoryService categoryService,
        ICategoryLayoutService
            categoryLayoutService) : base(validators)
    {
        var languageId = contextAccessor.WorkingLanguageId();

        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.Name.Required", languageId));
        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.PictureId))
            {
                var picture = await pictureService.GetPictureById(x.PictureId);
                if (picture == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.PictureId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (string.IsNullOrEmpty(x.PictureId))
                return true;

            //a picture is uploaded for the category with its reference and id, a new category has none yet
            var currentPictureId = string.IsNullOrEmpty(x.Id) ? null : (await categoryService.GetCategoryById(x.Id))?.PictureId;
            return await pictureService.MayUsePicture(x.PictureId, currentPictureId, Reference.Category, x.Id);
        }).WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.PictureId.NotOwned", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.ParentCategoryId))
            {
                var category = await categoryService.GetCategoryById(x.ParentCategoryId);
                if (category == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.ParentCategoryId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.CategoryLayoutId))
            {
                var layout = await categoryLayoutService.GetCategoryLayoutById(x.CategoryLayoutId);
                if (layout == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.CategoryLayoutId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.Id))
            {
                var category = await categoryService.GetCategoryById(x.Id);
                if (category == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Category.Fields.Id.NotExists", languageId));
    }
}