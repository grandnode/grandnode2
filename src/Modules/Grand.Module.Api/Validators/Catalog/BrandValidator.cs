using FluentValidation;
using Grand.Module.Api.Extensions;
using Grand.Module.Api.DTOs.Catalog;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.Validators.Catalog;

public class BrandValidator : BaseGrandValidator<BrandDto>
{
    public BrandValidator(IEnumerable<IValidatorConsumer<BrandDto>> validators,
        ITranslationService translationService,
        IContextAccessor contextAccessor, IPictureService pictureService, IBrandService brandService,
        IBrandLayoutService brandLayoutService)
        : base(validators)
    {
        var languageId = contextAccessor.WorkingLanguageId();

        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Api.Catalog.Brand.Fields.Name.Required", languageId));
        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.PictureId))
            {
                var picture = await pictureService.GetPictureById(x.PictureId);
                if (picture == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Brand.Fields.PictureId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (string.IsNullOrEmpty(x.PictureId))
                return true;

            //a picture is uploaded for the brand with its reference and id, a new brand has none yet
            var currentPictureId = string.IsNullOrEmpty(x.Id) ? null : (await brandService.GetBrandById(x.Id))?.PictureId;
            return await pictureService.MayUsePicture(x.PictureId, currentPictureId, Reference.Brand, x.Id);
        }).WithMessage(translationService.GetResource("Api.Catalog.Brand.Fields.PictureId.NotOwned", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.BrandLayoutId))
            {
                var layout = await brandLayoutService.GetBrandLayoutById(x.BrandLayoutId);
                if (layout == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Brand.Fields.BrandLayoutId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.Id))
            {
                var brand = await brandService.GetBrandById(x.Id);
                if (brand == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Brand.Fields.Id.NotExists", languageId));
    }
}