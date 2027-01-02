using Grand.Business.Common.Services.Localization;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Localization;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Message;
using Grand.Infrastructure.Caching.Redis;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Common.Tests.Services.Localization;

[TestClass]
public class TranslationServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private IRepository<TranslationResource> _repository;
    private MemoryCacheBase _cacheBase;

    private TranslationService _translationService;

    public TranslationServiceTests()
    {
        _repository = new MongoDBRepositoryTest<TranslationResource>();

        _mediatorMock = new Mock<IMediator>();
        _cacheBase = new MemoryCacheBase(MemoryCacheBase.CreateMemoryCache(CacheConfig), CacheConfig);
        _translationService = new TranslationService(_repository, _mediatorMock.Object, _cacheBase);
    }

    private static CacheConfig CacheConfig => new() { DefaultCacheTimeMinutes = 10 };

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
    public async Task GetResource_AfterCacheClear_ReadsTheRepositoryAgain()
    {
        var resource = new TranslationResource { LanguageId = "clear", Name = "name", Value = "old" };
        await _translationService.InsertTranslateResource(resource);
        Assert.AreEqual("old", _translationService.GetResource("name", "clear"));

        //written past the service, as another instance writes it
        resource.Value = "new";
        await _repository.UpdateAsync(resource);
        await _cacheBase.Clear();

        Assert.AreEqual("new", _translationService.GetResource("name", "clear"));
    }

    [TestMethod]
    public async Task UpdateTranslateResource_TellsTheOtherInstancesToDropTheLanguage()
    {
        var messageBus = new Mock<IMessageBus>();
        var cache = new RedisMessageCacheManager(MemoryCacheBase.CreateMemoryCache(CacheConfig), messageBus.Object,
            CacheConfig);
        var service = new TranslationService(_repository, _mediatorMock.Object, cache);
        var resource = new TranslationResource { LanguageId = "bus", Name = "name", Value = "value" };
        await _repository.InsertAsync(resource);

        await service.UpdateTranslateResource(resource);

        messageBus.Verify(x => x.PublishAsync(It.Is<MessageEvent>(m =>
            m.Key == "Grand.translate.all-bus" && m.MessageType == (int)MessageEventType.RemoveKey)), Times.Once);
    }

    [TestMethod]
    public void GetResource_ConcurrentFirstReads_LoadTheLanguageOnce()
    {
        var service = new CountingTranslationService(_repository, _mediatorMock.Object, _cacheBase)
            { LoadTime = TimeSpan.FromMilliseconds(200) };
        var threads = Enumerable.Range(0, 8)
            .Select(_ => new Thread(() => service.GetResource("name", "concurrent")))
            .ToList();

        threads.ForEach(x => x.Start());
        threads.ForEach(x => x.Join());

        Assert.AreEqual(1, service.Loads);
    }

    [TestMethod]
    public async Task InsertTranslateResource_Many_LoadTheLanguageOnlyWhenItIsRead()
    {
        var service = new CountingTranslationService(_repository, _mediatorMock.Object, _cacheBase);
        service.GetResource("name0", "many");

        for (var i = 0; i < 5; i++)
            await service.InsertTranslateResource(new TranslationResource
                { LanguageId = "many", Name = $"name{i}", Value = $"value{i}" });

        Assert.AreEqual("value4", service.GetResource("name4", "many"));
        Assert.AreEqual(2, service.Loads);
    }

    [TestMethod]
    public async Task GetResource_FailedLoad_IsTriedAgain()
    {
        await _translationService.InsertTranslateResource(new TranslationResource
            { LanguageId = "failed", Name = "name", Value = "value" });
        var service = new CountingTranslationService(_repository, _mediatorMock.Object, _cacheBase) { Fail = true };
        Assert.ThrowsExactly<TimeoutException>(() => service.GetResource("name", "failed"));

        service.Fail = false;

        Assert.AreEqual("value", service.GetResource("name", "failed"));
    }

    private class CountingTranslationService(
        IRepository<TranslationResource> repository,
        IMediator mediator,
        ICacheBase cacheBase) : TranslationService(repository, mediator, cacheBase)
    {
        private int _loads;

        public int Loads => _loads;
        public TimeSpan LoadTime { get; init; }
        public bool Fail { get; set; }

        public override IList<TranslationResource> GetAllResources(string languageId)
        {
            Interlocked.Increment(ref _loads);
            Thread.Sleep(LoadTime);
            return Fail ? throw new TimeoutException() : base.GetAllResources(languageId);
        }
    }
}