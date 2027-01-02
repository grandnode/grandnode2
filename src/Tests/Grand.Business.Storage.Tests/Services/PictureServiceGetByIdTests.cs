using Grand.Business.Storage.Services;
using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Common;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Infrastructure.Caching;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using Moq;
using Grand.Business.Core.Interfaces.Storage;

namespace Grand.Business.Storage.Tests.Services;

/// <summary>
///     What GetPictureById reads from a real database: every field of the picture except the binary
/// </summary>
[TestClass]
public class PictureServiceGetByIdTests
{
    [TestMethod]
    public async Task GetPictureById_MongoDb_ReturnsEveryFieldButTheBinary()
    {
        await AssertEveryFieldButTheBinary(new MongoDBRepositoryTest<Picture>());
    }

    [TestMethod]
    public async Task GetPictureById_LiteDb_ReturnsEveryFieldButTheBinary()
    {
        await AssertEveryFieldButTheBinary(new LiteDBRepositoryMock<Picture>());
    }

    [TestMethod]
    public async Task GetPictureById_DocumentWithoutLocales_ReturnsAnEmptyList()
    {
        var repository = new MongoDBRepositoryTest<Picture>();
        await repository.Collection.Database.GetCollection<BsonDocument>(nameof(Picture))
            .InsertOneAsync(new BsonDocument { { "_id", "1" }, { "MimeType", "image/png" } });

        var picture = await Service(repository).GetPictureById("1");

        Assert.AreEqual("image/png", picture!.MimeType);
        Assert.IsEmpty(picture.Locales);
    }

    [TestMethod]
    public async Task GetPictureById_UnknownId_ReturnsNull()
    {
        var picture = await Service(new MongoDBRepositoryTest<Picture>()).GetPictureById("missing");

        Assert.IsNull(picture);
    }

    private static async Task AssertEveryFieldButTheBinary(IRepository<Picture> repository)
    {
        var stored = new Picture {
            PictureBinary = [1, 2, 3],
            AltAttribute = "alt",
            IsNew = true,
            MimeType = "image/png",
            SeoFilename = "name",
            TitleAttribute = "title",
            Reference = Reference.Product,
            ObjectId = "product",
            Style = "style",
            ExtraField = "extra",
            Locales = [new TranslationEntity { LanguageId = "en", LocaleKey = "AltAttribute", LocaleValue = "value" }]
        };
        await repository.InsertAsync(stored);
        await repository.InsertAsync(new Picture { MimeType = "image/jpeg" });

        var picture = await Service(repository).GetPictureById(stored.Id);

        Assert.IsNull(picture!.PictureBinary);
        Assert.AreEqual(stored.Id, picture.Id);
        Assert.AreEqual("alt", picture.AltAttribute);
        Assert.IsTrue(picture.IsNew);
        Assert.AreEqual("image/png", picture.MimeType);
        Assert.AreEqual("name", picture.SeoFilename);
        Assert.AreEqual("title", picture.TitleAttribute);
        Assert.AreEqual(Reference.Product, picture.Reference);
        Assert.AreEqual("product", picture.ObjectId);
        Assert.AreEqual("style", picture.Style);
        Assert.AreEqual("extra", picture.ExtraField);
        var locale = picture.Locales.Single();
        Assert.AreEqual("en", locale.LanguageId);
        Assert.AreEqual("AltAttribute", locale.LocaleKey);
        Assert.AreEqual("value", locale.LocaleValue);
    }

    private static PictureService Service(IRepository<Picture> repository)
    {
        var cache = new Mock<ICacheBase>();
        cache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<Picture?>>>()))
            .Returns((string _, Func<Task<Picture?>> acquire) => acquire());
        return new PictureService(repository, Mock.Of<ILogger<PictureService>>(), Mock.Of<IMediator>(), cache.Object,
            Mock.Of<IMediaFileStore>(), new MediaSettings(), new StorageSettings());
    }
}
