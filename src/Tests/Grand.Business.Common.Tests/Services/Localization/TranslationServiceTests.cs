using Grand.Business.Common.Events.Cache;
using Grand.Business.Common.Services.Localization;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Localization;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Message;
using Grand.Infrastructure.Caching.Redis;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Common.Tests.Services.Localization;

[TestClass]
public class TranslationServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private IRepository<TranslationResource> _repository;

    private TranslationService _translationService;

    public TranslationServiceTests()
    {
        _repository = new MongoDBRepositoryTest<TranslationResource>();

        _mediatorMock = new Mock<IMediator>();
        _translationService = new TranslationService(_repository, _mediatorMock.Object, NewCache());
    }

    [TestMethod]
    public async Task GetTranslateResourceByIdTest()
    {
        //Arrange
        var translationResource = new TranslationResource { Name = "name", LanguageId = "1", Value = "value" };
        await _translationService.InsertTranslateResource(translationResource);

        //Act
        var result = await _translationService.GetTranslateResourceById(translationResource.Id);

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task GetTranslateResourceByNameTest()
    {
        //Arrange
        var translationResource = new TranslationResource { Name = "name", LanguageId = "1" };
        await _translationService.InsertTranslateResource(translationResource);

        //Act
        var result =
            await _translationService.GetTranslateResourceByName(translationResource.Name,
                translationResource.LanguageId);

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task GetAllResourcesTest()
    {
        //Arrange
        await _translationService.InsertTranslateResource(new TranslationResource
            { LanguageId = "1", Name = "test1", Value = "val1" });
        await _translationService.InsertTranslateResource(new TranslationResource
            { LanguageId = "1", Name = "test2", Value = "val2" });
        await _translationService.InsertTranslateResource(new TranslationResource
            { LanguageId = "2", Name = "test3", Value = "val3" });

        //Act
        var result = _translationService.GetAllResources("1");

        //Assert
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task InsertTranslateResourceTest()
    {
        //Arrange
        var translationResource = new TranslationResource { Name = "name", LanguageId = "1" };

        //Act
        await _translationService.InsertTranslateResource(translationResource);

        //Assert
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public async Task UpdateTranslateResourceTest()
    {
        //Arrange
        var translationResource = new TranslationResource { Name = "name", Value = "value", LanguageId = "1" };
        await _translationService.InsertTranslateResource(translationResource);

        //Act
        translationResource.Name = "name2";
        await _translationService.UpdateTranslateResource(translationResource);

        //Assert
        Assert.AreEqual(translationResource.Name,
            _repository.Table.First(x => x.Id == translationResource.Id).Name);
    }

    [TestMethod]
    public async Task DeleteTranslateResourceTest()
    {
        //Arrange
        var translationResource = new TranslationResource { Name = "name", Value = "value", LanguageId = "1" };
        await _translationService.InsertTranslateResource(translationResource);

        //Act
        await _translationService.DeleteTranslateResource(translationResource);

        //Assert
        Assert.AreEqual(0, _repository.Table.Count());
    }

    [TestMethod]
    public async Task GetResourceTest()
    {
        //Arrange
        await _translationService.InsertTranslateResource(new TranslationResource
            { Name = "name1", Value = "value1", LanguageId = "1" });
        await _translationService.InsertTranslateResource(new TranslationResource
            { Name = "name2", Value = "value2", LanguageId = "1" });
        await _translationService.InsertTranslateResource(new TranslationResource
            { Name = "name3", Value = "value3", LanguageId = "2" });

        //Act
        var result = _translationService.GetResource("name1", "1");

        //Assert
        Assert.AreEqual("value1", result);
    }


    [TestMethod]
    public async Task ExportResourcesToXmlTest()
    {
        //Arrange
        await _translationService.InsertTranslateResource(new TranslationResource
            { Name = "name1", Value = "value1", LanguageId = "1" });

        //Act
        var result = await _translationService.ExportResourcesToXml(new Language { Id = "1", Name = "en" });

        //Assert
        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"utf-16\"?><Language Name=\"en\"><Resource Name=\"name1\" Area=\"Common\"><Value>value1</Value></Resource></Language>",
            result);
    }

    [TestMethod]
    public async Task ImportResourcesFromXmlTest()
    {
        //Act
        await _translationService.ImportResourcesFromXml(new Language { Id = "1", Name = "en" },
            "<?xml version=\"1.0\" encoding=\"utf-16\"?><Language Name=\"en\"><Resource Name=\"name1\" Area=\"Common\"><Value>value1</Value></Resource></Language>");

        //Assert
        Assert.IsTrue(_repository.Table.Any());
    }

    [TestMethod]
    public async Task ImportResourcesFromXml_WithoutCurrentCustomer_InsertsResources()
    {
        //Act
        await _translationService.ImportResourcesFromXml(new Language { Id = "1", Name = "en" },
            "<?xml version=\"1.0\" encoding=\"utf-16\"?><Language Name=\"en\"><Resource Name=\"name2\" Area=\"Common\"><Value>value2</Value></Resource></Language>");

        //Assert
        Assert.IsTrue(_repository.Table.Any(x => x.Name == "name2"));
    }

    [TestMethod]
    public async Task ImportResourcesFromXmlInstallTest()
    {
        //Act
        await _translationService.ImportResourcesFromXmlInstall(new Language { Id = "1", Name = "en" },
            "<?xml version=\"1.0\" encoding=\"utf-16\"?><Language Name=\"en\"><Resource Name=\"name1\" Area=\"Common\"><Value>value1</Value></Resource></Language>");

        //Assert
        Assert.IsTrue(_repository.Table.Any());
    }

    [TestMethod]
    public async Task GetResource_AfterLoadLanguageResources_ReadsTheCache()
    {
        //Arrange
        var cache = NewCache();
        await _repository.InsertAsync(new TranslationResource { Name = "name1", Value = "value1", LanguageId = "1" });
        await new TranslationService(_repository, _mediatorMock.Object, cache).LoadLanguageResources("1");
        //written behind the service's back: only a read of the database would see it
        await _repository.InsertAsync(new TranslationResource { Name = "name2", Value = "value2", LanguageId = "1" });

        //Act
        var service = new TranslationService(_repository, _mediatorMock.Object, cache);

        //Assert
        Assert.AreEqual("value1", service.GetResource("name1", "1"));
        Assert.AreEqual("name2", service.GetResource("name2", "1"));
    }

    [TestMethod]
    public async Task GetResource_WithoutLoadedResources_ReadsTheLanguageOnceForTheScope()
    {
        //Arrange
        var cache = NewCache();
        var service = new TranslationService(_repository, _mediatorMock.Object, cache);
        await _repository.InsertAsync(new TranslationResource { Name = "name1", Value = "value1", LanguageId = "1" });
        Assert.AreEqual("value1", service.GetResource("name1", "1"));

        //Act
        await _repository.InsertAsync(new TranslationResource { Name = "name2", Value = "value2", LanguageId = "1" });

        //Assert
        //kept for the rest of the scope
        Assert.AreEqual("name2", service.GetResource("name2", "1"));
        //but not put into the cache: another scope reads the language itself
        Assert.AreEqual("value2",
            new TranslationService(_repository, _mediatorMock.Object, cache).GetResource("name2", "1"));
    }

    [TestMethod]
    public async Task UpdateTranslateResource_InAnotherScope_TheCachedLanguageIsReadAgain()
    {
        //Arrange
        var cache = NewCache();
        var mediator = MediatorWithCacheEventHandler(cache);
        var resource = new TranslationResource { Name = "name1", Value = "before", LanguageId = "1" };
        await _repository.InsertAsync(resource);
        var reading = new TranslationService(_repository, mediator, cache);
        await reading.LoadLanguageResources("1");
        Assert.AreEqual("before", reading.GetResource("name1", "1"));

        //Act
        resource.Value = "after";
        await new TranslationService(_repository, mediator, cache).UpdateTranslateResource(resource);

        //Assert
        Assert.AreEqual("after", reading.GetResource("name1", "1"));
    }

    [TestMethod]
    public async Task UpdateTranslateResource_InAnotherHost_TheCachedLanguageIsReadAgainThere()
    {
        //Arrange
        //two processes, each with its own cache, joined by the message bus that removes a key in the other one
        var storefrontCache = NewCache();
        var bus = new Mock<IMessageBus>();
        bus.Setup(b => b.PublishAsync(It.IsAny<MessageEvent>()))
            .Returns((MessageEvent message) => storefrontCache.RemoveAsync(message.Key!, false));
        var adminCache = new RedisMessageCacheManager(new MemoryCache(new MemoryCacheOptions()), Mock.Of<IMediator>(),
            bus.Object, new CacheConfig { DefaultCacheTimeMinutes = 1 });

        var resource = new TranslationResource { Name = "name1", Value = "before", LanguageId = "1" };
        await _repository.InsertAsync(resource);
        var storefront = new TranslationService(_repository, Mock.Of<IMediator>(), storefrontCache);
        await storefront.LoadLanguageResources("1");
        Assert.AreEqual("before", storefront.GetResource("name1", "1"));

        //Act
        resource.Value = "after";
        await new TranslationService(_repository, MediatorWithCacheEventHandler(adminCache), adminCache)
            .UpdateTranslateResource(resource);

        //Assert
        Assert.AreEqual("after", storefront.GetResource("name1", "1"));
    }

    [TestMethod]
    public async Task UpdateTranslateResource_InTheSameScope_ReadsTheNewValue()
    {
        //Arrange
        var resource = new TranslationResource { Name = "name1", Value = "before", LanguageId = "1" };
        await _repository.InsertAsync(resource);
        Assert.AreEqual("before", _translationService.GetResource("name1", "1"));

        //Act
        resource.Value = "after";
        await _translationService.UpdateTranslateResource(resource);

        //Assert
        Assert.AreEqual("after", _translationService.GetResource("name1", "1"));
    }

    [TestMethod]
    public async Task ImportResourcesFromXml_InAnotherScope_TheCachedLanguageIsReadAgain()
    {
        //Arrange
        var cache = NewCache();
        var reading = new TranslationService(_repository, _mediatorMock.Object, cache);
        await reading.LoadLanguageResources("1");
        Assert.AreEqual("name1", reading.GetResource("name1", "1"));

        //Act
        await new TranslationService(_repository, _mediatorMock.Object, cache).ImportResourcesFromXml(
            new Language { Id = "1", Name = "en" },
            "<?xml version=\"1.0\" encoding=\"utf-16\"?><Language Name=\"en\"><Resource Name=\"name1\" Area=\"Common\"><Value>value1</Value></Resource></Language>");

        //Assert
        Assert.AreEqual("value1", reading.GetResource("name1", "1"));
    }

    private static MemoryCacheBase NewCache()
    {
        return new MemoryCacheBase(new MemoryCache(new MemoryCacheOptions()), Mock.Of<IMediator>(),
            new CacheConfig { DefaultCacheTimeMinutes = 1 });
    }

    //publishes the entity events of translation resources to their cache event handler, as the mediator does
    private static IMediator MediatorWithCacheEventHandler(ICacheBase cache)
    {
        var handler = new TranslationResourceCacheEventHandler(cache);
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Publish(It.IsAny<EntityInserted<TranslationResource>>(), It.IsAny<CancellationToken>()))
            .Returns((EntityInserted<TranslationResource> n, CancellationToken ct) => handler.Handle(n, ct));
        mediator.Setup(m => m.Publish(It.IsAny<EntityUpdated<TranslationResource>>(), It.IsAny<CancellationToken>()))
            .Returns((EntityUpdated<TranslationResource> n, CancellationToken ct) => handler.Handle(n, ct));
        mediator.Setup(m => m.Publish(It.IsAny<EntityDeleted<TranslationResource>>(), It.IsAny<CancellationToken>()))
            .Returns((EntityDeleted<TranslationResource> n, CancellationToken ct) => handler.Handle(n, ct));
        return mediator.Object;
    }
}