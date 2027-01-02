using Grand.Business.Common.Services.Localization;
using Grand.Data;
using Grand.Domain.Localization;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Mediator;

namespace Grand.Web.Common.Localization;

public class RequestTranslationService(
    IRepository<TranslationResource> trRepository,
    IMediator mediator,
    ICacheBase cacheBase,
    IContextAccessor contextAccessor)
    : TranslationService(trRepository, mediator, cacheBase), IRequestTranslationService
{
    public string GetResource(string name)
    {
        var language = contextAccessor.CurrentWorkContext?.WorkingLanguage;
        return language != null ? GetResource(name, language.Id) : "";
    }
}
