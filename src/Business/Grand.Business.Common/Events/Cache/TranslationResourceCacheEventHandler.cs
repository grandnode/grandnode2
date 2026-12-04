using Grand.Domain.Localization;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Common.Events.Cache;

/// <summary>
///     Drops the cached translations of the written resource's language, in every instance
/// </summary>
public class TranslationResourceCacheEventHandler :
    INotificationHandler<EntityInserted<TranslationResource>>,
    INotificationHandler<EntityUpdated<TranslationResource>>,
    INotificationHandler<EntityDeleted<TranslationResource>>
{
    private readonly ICacheBase _cacheBase;

    public TranslationResourceCacheEventHandler(ICacheBase cacheBase)
    {
        _cacheBase = cacheBase;
    }

    public Task Handle(EntityInserted<TranslationResource> notification, CancellationToken cancellationToken)
    {
        return ClearLanguage(notification.Entity);
    }

    public Task Handle(EntityUpdated<TranslationResource> notification, CancellationToken cancellationToken)
    {
        return ClearLanguage(notification.Entity);
    }

    public Task Handle(EntityDeleted<TranslationResource> notification, CancellationToken cancellationToken)
    {
        return ClearLanguage(notification.Entity);
    }

    private Task ClearLanguage(TranslationResource resource)
    {
        return _cacheBase.RemoveAsync(string.Format(CacheKey.TRANSLATERESOURCES_ALL_KEY, resource.LanguageId));
    }
}
