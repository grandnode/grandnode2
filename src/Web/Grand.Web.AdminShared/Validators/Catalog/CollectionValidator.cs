using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;

namespace Grand.Web.AdminShared.Validators.Catalog;

public class CollectionValidator : BaseGrandValidator<CollectionModel>
{
    public CollectionValidator(
        IEnumerable<IValidatorConsumer<CollectionModel>> validators,
        ITranslationService translationService,
        IPictureService pictureService,
        ICollectionService collectionService)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Catalog.Collections.Fields.Name.Required"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            var collection = await collectionService.GetCollectionById(x.Id);
            return await pictureService.MayUsePicture(pictureId, collection?.PictureId, Reference.Collection, x.Id);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}