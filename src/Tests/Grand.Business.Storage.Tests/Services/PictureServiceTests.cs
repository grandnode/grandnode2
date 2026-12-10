using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Storage.Services;
using Grand.Data;
using Grand.Domain.Media;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Storage.Tests.Services;

/// <summary>
/// Exposes the protected GetThumbUrl method for testing.
/// </summary>
public class TestablePictureService(
    IRepository<Picture> pictureRepository,
    ILogger<PictureService> logger,
    IMediator mediator,
    ICacheBase cacheBase,
    IMediaFileStore mediaFileStore,
    MediaSettings mediaSettings,
    StorageSettings storageSettings)
    : PictureService(pictureRepository, logger, mediator, cacheBase, mediaFileStore, mediaSettings, storageSettings)
{
    public string? GetThumbUrlPublic(string thumbFileName, string? storeLocation = null)
        => GetThumbUrl(thumbFileName, storeLocation);
}

[TestClass]
public class PictureServiceTests
{
    private Mock<ICacheBase> _cacheMock;
    private Mock<ILogger<PictureService>> _logerMock;
    private Mock<IMediaFileStore> _mediaFileStoreMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<Picture>> _repoMock;
    private PictureService _service;
    private TestablePictureService _testablePictureService;

    private MediaSettings _settings;
    private StorageSettings _storagesettings;
    private Mock<IWebHostEnvironment> _webHostMock;
    private Mock<IWorkContext> _workContextMock;

    public PictureServiceTests()
    {
        _webHostMock = new Mock<IWebHostEnvironment>();
        _repoMock = new Mock<IRepository<Picture>>();
        _logerMock = new Mock<ILogger<PictureService>>();
        _mediatorMock = new Mock<IMediator>();
        _workContextMock = new Mock<IWorkContext>();
        _cacheMock = new Mock<ICacheBase>();
        _mediaFileStoreMock = new Mock<IMediaFileStore>();
        _settings = new MediaSettings();
        _storagesettings = new StorageSettings();
        _service = new PictureService(_repoMock.Object, _logerMock.Object, _mediatorMock.Object, _cacheMock.Object,
            _mediaFileStoreMock.Object, _settings, _storagesettings);
        _testablePictureService = new TestablePictureService(_repoMock.Object, _logerMock.Object,
            _mediatorMock.Object, _cacheMock.Object, _mediaFileStoreMock.Object, _settings, _storagesettings);
    }

    [TestMethod]
    public async Task GetPictureById_InvokeExpectedMethods()
    {
        await _service.GetPictureById("1");
        _cacheMock.Verify(c => c.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<Picture>>>()), Times.Once);
    }

    [TestMethod]
    public async Task LoadPictureBinary_FromDb()
    {
        _storagesettings.PictureStoreInDb = true;
        _repoMock.Setup(c => c.GetByIdAsync(It.IsAny<string>())).ReturnsAsync(new Picture {
            PictureBinary =
                []
        });
        await _service.LoadPictureBinary(new Picture());
        _repoMock.Verify(c => c.GetByIdAsync(It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task LoadPictureBinary_FromDb_InvokeRepository()
    {
        _repoMock.Setup(c => c.GetByIdAsync(It.IsAny<string>())).ReturnsAsync(new Picture {
            PictureBinary =
                []
        });
        await _service.LoadPictureBinary(new Picture(), true);
        _repoMock.Verify(c => c.GetByIdAsync(It.IsAny<string>()), Times.Once);
    }


    [TestMethod]
    public async Task LoadPictureBinary_FromFile_ReturnEmptyBytes()
    {
        _webHostMock.Setup(c => c.WebRootPath).Returns("~root/");
        var result = await _service.LoadPictureBinary(new Picture { Id = "id", MimeType = "image/jpeg" }, false);
        //we can't mock static class like File.Exist so, should return empty array
        Assert.IsNotNull(result);
        Assert.IsEmpty(result);
    }

    [TestMethod]
    [DataRow("image/jpeg", "jpeg")]
    [DataRow("image/pjpeg", "jpg")]
    [DataRow("image/png", "png")]
    [DataRow("image/x-png", "png")]
    [DataRow("image/gif", "gif")]
    [DataRow("image/webp", "webp")]
    [DataRow("image/x-icon", "ico")]
    [DataRow("image/PNG", "PNG")]
    [DataRow("text/html", "unknown")]
    [DataRow("image/svg+xml", "unknown")]
    [DataRow("image/html", "unknown")]
    [DataRow("a/..\\..\\x.aspx", "unknown")]
    public async Task LoadPictureBinary_FromFile_FileExtensionNamesImageFormatOnly(string mimeType, string extension)
    {
        string? path = null;
        _mediaFileStoreMock.Setup(c => c.GetFileInfo(It.IsAny<string>()))
            .Callback<string>(p => path = p)
            .ReturnsAsync((IFileStoreEntry?)null);

        await _service.LoadPictureBinary(new Picture { Id = "id", MimeType = mimeType }, false);

        Assert.IsNotNull(path);
        Assert.IsTrue(path.EndsWith($"/id_0.{extension}"), path);
    }

    [TestMethod]
    public async Task GetPictureUrl_InovkeCacheQuery()
    {
        await _service.GetPictureUrl("picture id");
        _cacheMock.Verify(c => c.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<string>>>()), Times.Once);
    }

    [TestMethod]
    public async Task InsertPicture_InvokeExpectedMethods()
    {
        _storagesettings.PictureStoreInDb = true;
        await _service.InsertPicture([], "image/jpeg", "image", validateBinary: false);
        _repoMock.Verify(c => c.InsertAsync(It.IsAny<Picture>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Picture>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task UpdatePicture_InvokeExpectedMethods_PublishEvent()
    {
        _storagesettings.PictureStoreInDb = true;
        _cacheMock.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<Picture>>>()))
            .ReturnsAsync(new Picture());
        _repoMock.Setup(c => c.GetByIdAsync(It.IsAny<string>())).ReturnsAsync(new Picture {
            PictureBinary =
                []
        });
        await _service.UpdatePicture("1", [], "image/jpeg", "image", validateBinary: false);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Picture>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task UpdatePicture_PictureModel_InvokeExpectedMethods()
    {
        _storagesettings.PictureStoreInDb = true;
        await _service.UpdatePicture(new Picture());
        _repoMock.Verify(c => c.UpdateAsync(It.IsAny<Picture>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Picture>>(), default), Times.Once);
    }

    [TestMethod]
    public void GetPictureSeName_ReturnExpectedValue()
    {
        Assert.AreEqual("productname", _service.GetPictureSeName("productName"));
        Assert.AreEqual("product-name", _service.GetPictureSeName("product-Name"));
        Assert.AreEqual("product-name", _service.GetPictureSeName("Product-Name"));
        Assert.AreEqual("productname-2", _service.GetPictureSeName("ProductName-2"));
    }

    [TestMethod]
    public async Task DeletePicture_ValidArguments_InvokeRepositoryAndPublishEvent()
    {
        await _service.DeletePicture(new Picture());
        _repoMock.Verify(c => c.DeleteAsync(It.IsAny<Picture>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Picture>>(), default), Times.Once);
    }

    [TestMethod]
    public void GetThumbUrl_WithAbsoluteStoreLocation_ReturnsValidAbsoluteUrl()
    {
        const string storeLocation = "https://example.com/";
        const string thumbFileName = "sample_123.jpeg";

        var result = _testablePictureService.GetThumbUrlPublic(thumbFileName, storeLocation);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.StartsWith("https://"), $"Expected URL to start with 'https://' but got: {result}");
        Assert.IsTrue(result.Contains(thumbFileName), $"Expected URL to contain thumb filename but got: {result}");
        Assert.IsFalse(result.StartsWith("/https://"), $"URL must not have a leading slash before the scheme: {result}");
    }

    [TestMethod]
    public void GetThumbUrl_WithNoStoreLocation_ReturnsRelativePath()
    {
        const string thumbFileName = "sample_123.jpeg";

        var result = _testablePictureService.GetThumbUrlPublic(thumbFileName);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.StartsWith("/"), $"Expected relative path to start with '/' but got: {result}");
        Assert.IsTrue(result.Contains(thumbFileName), $"Expected path to contain thumb filename but got: {result}");
    }
}