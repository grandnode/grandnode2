using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;

namespace Grand.Web.AdminShared.Validators.Catalog;

public class CategoryValidator : BaseGrandValidator<CategoryModel>
{
    public CategoryValidator(
        IEnumerable<IValidatorConsumer<CategoryModel>> validators,
        ITranslationService translationService,
        IPictureService pictureService,
        ICategoryService categoryService)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Catalog.Categories.Fields.Name.Required"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            var category = await categoryService.GetCategoryById(x.Id);
            return await pictureService.MayUsePicture(pictureId, category?.PictureId, Reference.Category, x.Id);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}