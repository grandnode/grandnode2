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
    private Mock<IDownloadService> _downloadServiceMock;
    private Mock<IMediator> _mediatorMock;
    private IRepository<ContactUs> _repository;

    public ContactUsServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ContactUs>();
        _mediatorMock = new Mock<IMediator>();
        _downloadServiceMock = new Mock<IDownloadService>();
        _contactUsService = CreateService(_repository);
    }

    private ContactUsService CreateService(IRepository<ContactUs> repository)
    {
        return new ContactUsService(repository, _mediatorMock.Object, _downloadServiceMock.Object,
            new Mock<ILogger<ContactUsService>>().Object);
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

        await DeleteOlderThan_RemovesOnlyOlder(repository, CreateService(repository));
    }

    [TestMethod]
    public async Task DeleteOlderThan_DeletesTheUploadedFileOfTheAttribute()
    {
        await _repository.ClearAsync();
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

    private static async Task DeleteOlderThan_RemovesOnlyOlder(IRepository<ContactUs> repository,
        ContactUsService service)
    {
        await repository.ClearAsync();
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
