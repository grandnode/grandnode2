using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Cms;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.News;

namespace Grand.Web.AdminShared.Validators.News;

public class NewsItemValidator : BaseGrandValidator<NewsItemModel>
{
    public NewsItemValidator(
        IEnumerable<IValidatorConsumer<NewsItemModel>> validators,
        ITranslationService translationService,
        IPictureService pictureService,
        INewsService newsService)
        : base(validators)
    {
        RuleFor(x => x.Title).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Content.News.NewsItems.Fields.Title.Required"));
        RuleFor(x => x.Short).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Content.News.NewsItems.Fields.Short.Required"));
        RuleFor(x => x.Full).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Content.News.NewsItems.Fields.Full.Required"));
        RuleFor(x => x.PictureId).MustAsync(async (x, pictureId, _) =>
        {
            if (string.IsNullOrEmpty(pictureId)) return true;

            var newsItem = await newsService.GetNewsById(x.Id);
            return await pictureService.MayUsePicture(pictureId, newsItem?.PictureId, Reference.News, x.Id);
        }).WithMessage(translationService.GetResource("Admin.Picture.NotOwned"));
    }
}