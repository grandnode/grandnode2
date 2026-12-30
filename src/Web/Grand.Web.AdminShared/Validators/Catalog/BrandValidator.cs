using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Catalog;

public class BrandValidator : BaseGrandValidator<BrandModel>
{
    public BrandValidator(
        IEnumerable<IValidatorConsumer<BrandModel>> validators,
        IRequestTranslationService translationService,
        IPictureService pictureService,
        IBrandService brandService)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Catalog.Brands.Fields.Name.Required"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            var brand = await brandService.GetBrandById(x.Id);
            return await pictureService.MayUsePicture(pictureId, brand?.PictureId, Reference.Brand, x.Id);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}