using Grand.Business.Storage.Services;
using Grand.Data;
using Grand.Domain.Media;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Storage.Tests.Services;

[TestClass]
public class DownloadServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<Download>> _repositoryMock;
    private DownloadService _service;
    private Mock<IStoreFilesContext> _storeFilesContext;

    public DownloadServiceTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _repositoryMock = new Mock<IRepository<Download>>();
        _storeFilesContext = new Mock<IStoreFilesContext>();
        _service = new DownloadService(_repositoryMock.Object, _storeFilesContext.Object, _mediatorMock.Object);
    }

    [TestMethod]
    public async Task GetDownloadById_InvokeExpectedMethod()
    {
        _repositoryMock.Setup(c => c.GetByIdAsync(It.IsAny<string>()))
            .ReturnsAsync(new Download { DownloadUrl = "url", UseDownloadUrl = true });
        var result = await _service.GetDownloadById("id");
        _repositoryMock.Verify(c => c.GetByIdAsync(It.IsAny<string>()), Times.Once);
        Assert.IsNotNull(result);
        Assert.AreEqual("url", result.DownloadUrl);
    }

    [TestMethod]
    public async Task GetDownloadById_WithoutBinary_FileNotRead()
    {
        _repositoryMock.Setup(c => c.GetByIdAsync("id"))
            .ReturnsAsync(new Download { Id = "id", DownloadObjectId = "file1" });

        var result = await _service.GetDownloadById("id", false);

        Assert.IsNull(result!.DownloadBinary);
        _storeFilesContext.Verify(c => c.BucketDownload(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task OpenDownloadStream_StoredFile_StreamOfTheFile()
    {
        var file = new MemoryStream([1, 2, 3]);
        _storeFilesContext.Setup(c => c.BucketOpenDownloadStream("file1")).ReturnsAsync(file);

        var result = await _service.OpenDownloadStream(new Download { DownloadObjectId = "file1" });

        Assert.AreSame(file, result);
    }

    [TestMethod]
    public async Task OpenDownloadStream_UrlOrRecordOnly_Null()
    {
        Assert.IsNull(await _service.OpenDownloadStream(new Download { UseDownloadUrl = true, DownloadObjectId = "file1" }));
        Assert.IsNull(await _service.OpenDownloadStream(new Download { DownloadBinary = [1] }));
        _storeFilesContext.Verify(c => c.BucketOpenDownloadStream(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task InsertDownload_InvokeExpectedMethod()
    {
        await _service.InsertDownload(new Download { UseDownloadUrl = true });
        _repositoryMock.Verify(c => c.InsertAsync(It.IsAny<Download>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Download>>(), default), Times.Once);
    }

    [TestMethod]
    public void InsertDownload_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.InsertDownload(null!));
    }

    [TestMethod]
    public async Task UpdateDownload_InvokeExpectedMethod()
    {
        await _service.UpdateDownload(new Download { UseDownloadUrl = true });
        _repositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Download>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Download>>(), default), Times.Once);
    }

    [TestMethod]
    public void UpdateDownload_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.UpdateDownload(null!));
    }

    [TestMethod]
    public async Task DeleteDownload_InvokeExpectedMethod()
    {
        await _service.DeleteDownload(new Download { UseDownloadUrl = true });
        _repositoryMock.Verify(c => c.DeleteAsync(It.IsAny<Download>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Download>>(), default), Times.Once);
    }

    [TestMethod]
    public void DeleteDownload_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.DeleteDownload(null!));
    }

    [TestMethod]
    public async Task DeleteDownloadById_DeletesTheRecordAndItsFileWithoutLoadingTheFile()
    {
        var download = new Download { DownloadObjectId = "object" };
        _repositoryMock.Setup(c => c.GetByIdAsync("id")).ReturnsAsync(download);

        await _service.DeleteDownloadById("id");

        _repositoryMock.Verify(c => c.DeleteAsync(download), Times.Once);
        _storeFilesContext.Verify(c => c.BucketDelete("object"), Times.Once);
        _storeFilesContext.Verify(c => c.BucketDownload(It.IsAny<string>()), Times.Never);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Download>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task DeleteDownloadById_MissingDownload_DoesNothing()
    {
        await _service.DeleteDownloadById("missing");

        _repositoryMock.Verify(c => c.DeleteAsync(It.IsAny<Download>()), Times.Never);
        _storeFilesContext.Verify(c => c.BucketDelete(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task DeleteDownloadById_NoIdentifier_DoesNothing()
    {
        await _service.DeleteDownloadById(null);

        _repositoryMock.Verify(c => c.GetByIdAsync(It.IsAny<string>()), Times.Never);
    }
}