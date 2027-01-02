using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Data;
using Grand.Domain.Localization;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Extensions;
using Grand.SharedKernel.Extensions;
using Grand.Mediator;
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

    private static readonly object CacheLock = new();

    private readonly IRepository<TranslationResource> _translationRepository;
    private readonly IMediator _mediator;
    private readonly ICacheBase _cacheBase;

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

        //cache
        await RemoveCachedResources(translateResource.LanguageId);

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

        //cache
        await RemoveCachedResources(translateResource.LanguageId);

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

        //cache
        await RemoveCachedResources(translateResource.LanguageId);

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
        await RemoveCachedResources(language.Id);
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
        await RemoveCachedResources(language.Id);
    }

    private Dictionary<string, string> GetLanguageResources(string languageId)
    {
        var key = string.Format(CacheKey.TRANSLATERESOURCES_ALL_KEY, languageId);
        if (!_cacheBase.TryGet<Lazy<Dictionary<string, string>>>(key, out var resources))
        {
            //there is no synchronous read-through, so the cached value is a Lazy: storing it reads nothing, and
            //under the lock GetAsync is never contended and completes synchronously. The first read of the Lazy
            //loads the language, and the callers that arrive meanwhile wait for that one load
            lock (CacheLock)
                resources = _cacheBase.GetAsync(key, () => Task.FromResult(
                        new Lazy<Dictionary<string, string>>(() => CreateLanguageResourcesDictionary(languageId))))
                    .GetAwaiter().GetResult();
        }

        try
        {
            return resources.Value;
        }
        catch
        {
            //a Lazy keeps its exception, so it must not stay cached; the other instances have nothing to remove
            _ = _cacheBase.RemoveAsync(key, false);
            throw;
        }
    }

    private Task RemoveCachedResources(string? languageId)
    {
        //a resource without a language belongs to no cached dictionary
        return languageId == null
            ? Task.CompletedTask
            : _cacheBase.RemoveAsync(string.Format(CacheKey.TRANSLATERESOURCES_ALL_KEY, languageId));
    }

    private Dictionary<string, string> CreateLanguageResourcesDictionary(string languageId)
    {
        return GetAllResources(languageId)
            .GroupBy(r => r.Name ?? string.Empty)
            .ToDictionary(
                g => g.Key,
                g => g.First().Value ?? string.Empty);
    }

    #endregion
}