using FluentValidation;
using Grand.Module.Api.Extensions;
using Grand.Module.Api.DTOs.Catalog;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.Validators.Catalog;

public class CollectionValidator : BaseGrandValidator<CollectionDto>
{
    public CollectionValidator(IEnumerable<IValidatorConsumer<CollectionDto>> validators,
        ITranslationService translationService,
        IContextAccessor contextAccessor, IPictureService pictureService, ICollectionService collectionService,
        ICollectionLayoutService collectionLayoutService)
        : base(validators)
    {
        var languageId = contextAccessor.WorkingLanguageId();

        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Api.Catalog.Collection.Fields.Name.Required", languageId));
        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.PictureId))
            {
                var picture = await pictureService.GetPictureById(x.PictureId);
                if (picture == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Collection.Fields.PictureId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (string.IsNullOrEmpty(x.PictureId))
                return true;

            //a picture is uploaded for the collection with its reference and id, a new collection has none yet
            var currentPictureId = string.IsNullOrEmpty(x.Id) ? null : (await collectionService.GetCollectionById(x.Id))?.PictureId;
            return await pictureService.MayUsePicture(x.PictureId, currentPictureId, Reference.Collection, x.Id);
        }).WithMessage(translationService.GetResource("Api.Catalog.Collection.Fields.PictureId.NotOwned", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.CollectionLayoutId))
            {
                var layout = await collectionLayoutService.GetCollectionLayoutById(x.CollectionLayoutId);
                if (layout == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Collection.Fields.CollectionLayoutId.NotExists", languageId));

        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.Id))
            {
                var collection = await collectionService.GetCollectionById(x.Id);
                if (collection == null)
                    return false;
            }

            return true;
        }).WithMessage(translationService.GetResource("Api.Catalog.Collection.Fields.Id.NotExists", languageId));
    }
}