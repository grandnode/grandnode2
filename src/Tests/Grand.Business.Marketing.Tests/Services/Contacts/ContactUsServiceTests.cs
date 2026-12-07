using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Marketing.Services.Contacts;
using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Contacts;

[TestClass]
public class ContactUsServiceTests
{
    private ContactUsService _contactUsService;
    private IRepository<Download> _downloadRepository;
    private Mock<IDownloadService> _downloadServiceMock;
    private Mock<ILogger<ContactUsService>> _loggerMock;
    private Mock<IMediator> _mediatorMock;
    private IRepository<ContactUs> _repository;

    public ContactUsServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ContactUs>();
        _mediatorMock = new Mock<IMediator>();
        _downloadServiceMock = new Mock<IDownloadService>();
        _loggerMock = new Mock<ILogger<ContactUsService>>();
        _downloadRepository = new MongoDBRepositoryTest<Download>();
        _contactUsService = CreateService(_repository, _downloadRepository);
    }

    private ContactUsService CreateService(IRepository<ContactUs> repository, IRepository<Download> downloadRepository)
    {
        return new ContactUsService(repository, _mediatorMock.Object, downloadRepository, _downloadServiceMock.Object,
            _loggerMock.Object);
    }

    [TestMethod]
    public async Task DeleteContactUsTest()
    {
        //Arrange
        var contactUs = new ContactUs {
            FullName = "test"
        };
        await _contactUsService.InsertContactUs(contactUs);

        //Act
        await _contactUsService.DeleteContactUs(contactUs);

        //Assert
        Assert.IsNull(_repository.Table.FirstOrDefault(x => x.FullName == "test"));
        Assert.IsEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task ClearTableTest()
    {
        //Arrange
        await _contactUsService.InsertContactUs(new ContactUs());
        await _contactUsService.InsertContactUs(new ContactUs());
        await _contactUsService.InsertContactUs(new ContactUs());

        //Act
        await _contactUsService.ClearTable();

        //Assert
        Assert.IsEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task GetAllContactUsTest()
    {
        //Arrange
        await _contactUsService.InsertContactUs(new ContactUs());
        await _contactUsService.InsertContactUs(new ContactUs());
        await _contactUsService.InsertContactUs(new ContactUs());

        //Act
        var result = await _contactUsService.GetAllContactUs();

        //Assert
        Assert.HasCount(3, result);
    }

    [TestMethod]
    public async Task GetContactUsByIdTest()
    {
        //Arrange
        var contactUs = new ContactUs {
            FullName = "test"
        };
        await _contactUsService.InsertContactUs(contactUs);

        //Act
        var result = await _contactUsService.GetContactUsById(contactUs.Id);

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("test", result.FullName);
    }

    [TestMethod]
    public async Task InsertContactUsTest()
    {
        //Act
        var contactUs = new ContactUs {
            FullName = "test"
        };
        await _contactUsService.InsertContactUs(contactUs);

        //Assert
        Assert.IsNotEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task DeleteOlderThan_RemovesOnlyOlder()
    {
        await DeleteOlderThan_RemovesOnlyOlder(_repository, _contactUsService);
    }

    [TestMethod]
    public async Task DeleteOlderThan_LiteDb_RemovesOnlyOlder()
    {
        var repository = new LiteDBRepositoryMock<ContactUs>();

        await DeleteOlderThan_RemovesOnlyOlder(repository,
            CreateService(repository, new LiteDBRepositoryMock<Download>()));
    }

    [TestMethod]
    [DataRow("mongo")]
    [DataRow("litedb")]
    public async Task DeleteOlderThan_DeletesOnlyOldUploadsOfUnsentForms(string database)
    {
        IRepository<ContactUs> repository = database == "mongo"
            ? new MongoDBRepositoryTest<ContactUs>()
            : new LiteDBRepositoryMock<ContactUs>();
        IRepository<Download> downloadRepository = database == "mongo"
            ? new MongoDBRepositoryTest<Download>()
            : new LiteDBRepositoryMock<Download>();
        await repository.ClearAsync();
        await downloadRepository.ClearAsync();
        var old = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var unsentOld = await AddUpload(downloadRepository, old);
        var sentOld = await AddUpload(downloadRepository, old);
        await AddUpload(downloadRepository, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));
        var otherType = new Download { DownloadGuid = Guid.NewGuid(), DownloadType = DownloadType.Order };
        await downloadRepository.InsertAsync(otherType);
        otherType.CreatedOnUtc = old;
        await downloadRepository.UpdateAsync(otherType);
        //a message sent after the cutoff still refers to a file uploaded before it
        await Add(repository, "new", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
            new CustomAttribute { Key = "file-attribute", Value = sentOld.DownloadGuid.ToString() });

        await CreateService(repository, downloadRepository)
            .DeleteOlderThan(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        _downloadServiceMock.Verify(s => s.DeleteDownload(It.Is<Download>(d => d.Id == unsentOld.Id)), Times.Once);
        _downloadServiceMock.Verify(s => s.DeleteDownload(It.IsAny<Download>()), Times.Once);
        //the file of the sent form is kept because the query found its message, not because the query failed
        _loggerMock.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()), Times.Never);
    }

    private static async Task<Download> AddUpload(IRepository<Download> repository, DateTime createdOnUtc)
    {
        var download = new Download {
            DownloadGuid = Guid.NewGuid(), DownloadType = DownloadType.ContactAttribute, ReferenceId = "file-attribute"
        };
        await repository.InsertAsync(download);
        //the repository stamps the insert date, so the date is set afterwards
        download.CreatedOnUtc = createdOnUtc;
        await repository.UpdateAsync(download);
        return download;
    }

    [TestMethod]
    public async Task DeleteOlderThan_DeletesTheUploadedFileOfTheAttribute()
    {
        await _repository.ClearAsync();
        await _downloadRepository.ClearAsync();
        var uploaded = new Download {
            DownloadGuid = Guid.NewGuid(), DownloadType = DownloadType.ContactAttribute, ReferenceId = "file-attribute"
        };
        var otherAttribute = new Download {
            DownloadGuid = Guid.NewGuid(), DownloadType = DownloadType.ContactAttribute, ReferenceId = "other-attribute"
        };
        _downloadServiceMock.Setup(s => s.GetDownloadByGuid(uploaded.DownloadGuid)).ReturnsAsync(uploaded);
        _downloadServiceMock.Setup(s => s.GetDownloadByGuid(otherAttribute.DownloadGuid)).ReturnsAsync(otherAttribute);
        await Add(_repository, "old", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            new CustomAttribute { Key = "file-attribute", Value = uploaded.DownloadGuid.ToString() },
            new CustomAttribute { Key = "text-attribute", Value = otherAttribute.DownloadGuid.ToString() });

        await _contactUsService.DeleteOlderThan(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.IsEmpty(_repository.Table);
        _downloadServiceMock.Verify(s => s.DeleteDownload(uploaded), Times.Once);
        _downloadServiceMock.Verify(s => s.DeleteDownload(It.IsAny<Download>()), Times.Once);
    }

    [TestMethod]
    public async Task DeleteOlderThan_FileNotDeleted_KeepsItsMessage()
    {
        await _repository.ClearAsync();
        await _downloadRepository.ClearAsync();
        var uploaded = new Download {
            DownloadGuid = Guid.NewGuid(), DownloadType = DownloadType.ContactAttribute, ReferenceId = "file-attribute"
        };
        _downloadServiceMock.Setup(s => s.GetDownloadByGuid(uploaded.DownloadGuid)).ReturnsAsync(uploaded);
        _downloadServiceMock.Setup(s => s.DeleteDownload(uploaded)).ThrowsAsync(new IOException());
        await Add(_repository, "broken", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            new CustomAttribute { Key = "file-attribute", Value = uploaded.DownloadGuid.ToString() });
        await Add(_repository, "old", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        await _contactUsService.DeleteOlderThan(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.AreEqual("broken", _repository.Table.Single().FullName);
    }

    private async Task DeleteOlderThan_RemovesOnlyOlder(IRepository<ContactUs> repository,
        ContactUsService service)
    {
        await repository.ClearAsync();
        await _downloadRepository.ClearAsync();
        await Add(repository, "old", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Add(repository, "new", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));

        await service.DeleteOlderThan(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.AreEqual("new", repository.Table.Single().FullName);
    }

    private static async Task Add(IRepository<ContactUs> repository, string fullName, DateTime createdOnUtc,
        params CustomAttribute[] attributes)
    {
        var contactUs = new ContactUs {
            FullName = fullName, Email = "anna@shop.com", Enquiry = "enquiry", Attributes = attributes.ToList()
        };
        await repository.InsertAsync(contactUs);
        //the repository stamps the insert date, so the date is set afterwards
        contactUs.CreatedOnUtc = createdOnUtc;
        await repository.UpdateAsync(contactUs);
    }
}
