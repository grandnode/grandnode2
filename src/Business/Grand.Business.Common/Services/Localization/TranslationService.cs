using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Data;
using Grand.Domain.Localization;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Extensions;
using Grand.SharedKernel.Extensions;
using Grand.Mediator;
using System.Collections.Concurrent;
using System.Xml;

namespace Grand.Business.Common.Services.Localization;

/// <summary>
///     Provides information about translations
/// </summary>
public class TranslationService : ITranslationService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="trRepository">Translate resource repository</param>
    /// <param name="mediator">Mediator</param>
    /// <param name="cacheBase">Cache manager</param>
    public TranslationService(
        IRepository<TranslationResource> trRepository,
        IMediator mediator,
        ICacheBase cacheBase)
    {
        _translationRepository = trRepository;
        _mediator = mediator;
        _cacheBase = cacheBase;
    }

    #endregion

    #region Fields

    private readonly IRepository<TranslationResource> _translationRepository;
    private readonly IMediator _mediator;
    private readonly ICacheBase _cacheBase;

    //the translations of a language read without the cache, kept for the rest of this scope
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _uncachedResources = new();

    #endregion

    #region Methods

    /// <summary>
    ///     Gets a translate resource
    /// </summary>
    /// <param name="translateResourceId">Translate resource identifier</param>
    /// <returns>Translate resource</returns>
    public virtual Task<TranslationResource?> GetTranslateResourceById(string? translateResourceId)
    {
        return _translationRepository.GetByIdAsync(translateResourceId);
    }

    /// <summary>
    ///     Gets a translate resource
    /// </summary>
    /// <param name="name">A string representing a name</param>
    /// <param name="languageId">Language identifier</param>
    /// <returns>Translate resource</returns>
    public virtual async Task<TranslationResource?> GetTranslateResourceByName(string? name, string? languageId)
    {
        var query = from lsr in _translationRepository.Table
                    orderby lsr.Name
                    where lsr.LanguageId == languageId && lsr.Name == name
                    select lsr;
        var translateResource = await _translationRepository.FirstOrDefaultAsync(query);
        return translateResource;
    }

    /// <summary>
    ///     Gets all translate resources by language identifier
    /// </summary>
    /// <param name="languageId">Language identifier</param>
    /// <returns>Translate resources</returns>
    public virtual IList<TranslationResource> GetAllResources(string languageId)
    {
        return _translationRepository.Table.Where(x => x.LanguageId == languageId).ToList();
    }

    /// <summary>
    ///     Inserts a translate resource
    /// </summary>
    /// <param name="translateResource">Translate resource</param>
    public virtual async Task InsertTranslateResource(TranslationResource translateResource)
    {
        ArgumentNullException.ThrowIfNull(translateResource);

        translateResource.Name = translateResource.Name?.ToLowerInvariant();
        await _translationRepository.InsertAsync(translateResource);

        //the cached translations are dropped by the cache event handler
        DropUncachedResources(translateResource.LanguageId);

        //event notification
        await _mediator.EntityInserted(translateResource);
    }

    /// <summary>
    ///     Updates the translate resource
    /// </summary>
    /// <param name="translateResource">Translate resource</param>
    public virtual async Task UpdateTranslateResource(TranslationResource translateResource)
    {
        ArgumentNullException.ThrowIfNull(translateResource);

        translateResource.Name = translateResource.Name?.ToLowerInvariant();
        await _translationRepository.UpdateAsync(translateResource);

        //the cached translations are dropped by the cache event handler
        DropUncachedResources(translateResource.LanguageId);

        //event notification
        await _mediator.EntityUpdated(translateResource);
    }


    /// <summary>
    ///     Deletes a translate resource
    /// </summary>
    /// <param name="translateResource">Translate resource</param>
    public virtual async Task DeleteTranslateResource(TranslationResource translateResource)
    {
        ArgumentNullException.ThrowIfNull(translateResource);

        await _translationRepository.DeleteAsync(translateResource);

        //the cached translations are dropped by the cache event handler
        DropUncachedResources(translateResource.LanguageId);

        //event notification
        await _mediator.EntityDeleted(translateResource);
    }

    /// <summary>
    ///     Gets a resource string based on the specified ResourceKey property.
    /// </summary>
    /// <param name="name">A string representing a name.</param>
    /// <param name="languageId">Language identifier</param>
    /// <param name="defaultValue">Default value</param>
    /// <param name="returnEmptyIfNotFound">
    ///     A value indicating whether an empty string will be returned if a resource is not
    ///     found and default value is set to empty string
    /// </param>
    /// <returns>A string representing the requested resource string.</returns>
    public virtual string GetResource(string name, string? languageId, string? defaultValue = "",
        bool returnEmptyIfNotFound = false)
    {
        //a record without a language (an order placed before it was stored) reads the untranslated text
        languageId ??= string.Empty;
        name ??= string.Empty;
        name = name.Trim().ToLowerInvariant();

        GetLanguageResources(languageId).TryGetValue(name, out var result);

        if (!string.IsNullOrEmpty(result))
            return result;

        if (!string.IsNullOrEmpty(defaultValue)) result = defaultValue;
        else if (!returnEmptyIfNotFound) result = name;
        return result ?? string.Empty;
    }

    /// <summary>
    ///     Reads the translations of a language into the cache, so that GetResource needs no query
    /// </summary>
    /// <param name="languageId">Language identifier</param>
    public virtual Task LoadLanguageResources(string languageId)
    {
        return _cacheBase.GetAsync(LanguageResourcesKey(languageId), async () =>
        {
            var query = _translationRepository.Table.Where(x => x.LanguageId == languageId);
            return CreateLanguageResourcesDictionary(await _translationRepository.ToListAsync(query));
        });
    }

    /// <summary>
    ///     Export language resources to xml
    /// </summary>
    /// <param name="language">Language</param>
    /// <returns>Result in XML format</returns>
    public virtual async Task<string> ExportResourcesToXml(Language language)
    {
        ArgumentNullException.ThrowIfNull(language);
        var sb = new StringBuilder();

        var xwSettings = new XmlWriterSettings {
            ConformanceLevel = ConformanceLevel.Auto,
            Async = true
        };

        await using var stringWriter = new StringWriter(sb);
        await using var xmlWriter = XmlWriter.Create(stringWriter, xwSettings);
        await xmlWriter.WriteStartDocumentAsync();
        xmlWriter.WriteStartElement("Language");
        xmlWriter.WriteAttributeString("Name", language.Name);

        var resources = GetAllResources(language.Id);
        foreach (var resource in resources)
        {
            xmlWriter.WriteStartElement("Resource");
            xmlWriter.WriteAttributeString("Name", resource.Name);
            xmlWriter.WriteAttributeString("Area", resource.Area.ToString());
            xmlWriter.WriteElementString("Value", null, resource.Value);
            await xmlWriter.WriteEndElementAsync();
        }

        await xmlWriter.WriteEndElementAsync();
        await xmlWriter.WriteEndDocumentAsync();
        await xmlWriter.FlushAsync();
        return stringWriter.ToString();
    }

    /// <summary>
    ///     Import language resources from XML file
    /// </summary>
    /// <param name="language">Language</param>
    /// <param name="xml">XML</param>
    public virtual async Task ImportResourcesFromXml(Language language, string xml)
    {
        ArgumentNullException.ThrowIfNull(language);

        if (string.IsNullOrEmpty(xml))
            return;

        var xmlDoc = XmlExtensions.LanguageXmlDocument(xml);

        var translateResources = XmlExtensions.ParseTranslationResources(xmlDoc);

        foreach (var item in translateResources)
        {
            //bulk insert
            var resource = (from l in _translationRepository.Table
                            where l.Name == item.Name.ToLowerInvariant() && l.LanguageId == language.Id
                            select l).FirstOrDefault();

            if (resource != null)
            {
                //a resource the file does not change is not written
                var area = Enum.TryParse<TranslationResourceArea>(item.Area, out var areaEnum) ? areaEnum : resource.Area;
                if (resource.Value == item.Value && resource.Area == area)
                    continue;

                resource.Value = item.Value;
                resource.Area = area;
                await _translationRepository.UpdateAsync(resource);
            }
            else
            {
                _ = Enum.TryParse(item.Area, out TranslationResourceArea areaEnum);
                await _translationRepository.InsertAsync(new TranslationResource {
                    LanguageId = language.Id,
                    Name = item.Name.ToLowerInvariant(),
                    Value = item.Value,
                    Area = areaEnum
                });
            }
        }
        await ClearCachedResources(language.Id);
    }

    /// <summary>
    ///     Import language resources from XML file
    /// </summary>
    /// <param name="language">Language</param>
    /// <param name="xml">XML</param>
    public virtual async Task ImportResourcesFromXmlInstall(Language language, string xml)
    {
        ArgumentNullException.ThrowIfNull(language);

        if (string.IsNullOrEmpty(xml))
            return;

        var xmlDoc = XmlExtensions.LanguageXmlDocument(xml);

        var translateResources = XmlExtensions.ParseTranslationResources(xmlDoc);

        foreach (var item in translateResources)
        {
            _ = Enum.TryParse(item.Area, out TranslationResourceArea areaEnum);

            await _translationRepository.InsertAsync(new TranslationResource {
                LanguageId = language.Id,
                Name = item.Name.ToLowerInvariant(),
                Value = item.Value,
                Area = areaEnum,
                CreatedBy = "System"
            });
        }
        await ClearCachedResources(language.Id);
    }

    private static string LanguageResourcesKey(string languageId)
    {
        return string.Format(CacheKey.TRANSLATERESOURCES_ALL_KEY, languageId);
    }

    /// <summary>
    ///     Gets the translations of a language. Called for every translated text, which cannot wait for a query:
    ///     LoadLanguageResources reads the working language ahead when the work context is set. Without it - another
    ///     language, a scope with no work context, or the cache cleared meanwhile - the language is read here once
    ///     and kept for the rest of this scope
    /// </summary>
    private IReadOnlyDictionary<string, string> GetLanguageResources(string languageId)
    {
        if (_cacheBase.TryGet<IReadOnlyDictionary<string, string>>(LanguageResourcesKey(languageId), out var resources))
            return resources;

        return _uncachedResources.GetOrAdd(languageId, id => CreateLanguageResourcesDictionary(GetAllResources(id)));
    }

    /// <summary>
    ///     Drops the cached translations of a language in every instance, after a bulk write that publishes no entity events
    /// </summary>
    private async Task ClearCachedResources(string languageId)
    {
        DropUncachedResources(languageId);
        await _cacheBase.RemoveAsync(LanguageResourcesKey(languageId));
    }

    /// <summary>
    ///     Drops the translations of a language this scope read without the cache, once one of them is written
    /// </summary>
    private void DropUncachedResources(string? languageId)
    {
        //a resource without a language belongs to no dictionary
        if (languageId != null)
            _uncachedResources.TryRemove(languageId, out _);
    }

    private static IReadOnlyDictionary<string, string> CreateLanguageResourcesDictionary(
        IEnumerable<TranslationResource> resources)
    {
        return resources
            .GroupBy(r => r.Name ?? string.Empty)
            .ToDictionary(
                g => g.Key,
                g => g.First().Value ?? string.Empty);
    }

    #endregion
}