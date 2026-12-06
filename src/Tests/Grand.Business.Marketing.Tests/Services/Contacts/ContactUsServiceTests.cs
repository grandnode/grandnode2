using Grand.Business.Marketing.Services.Contacts;
using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Messages;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Contacts;

[TestClass]
public class ContactUsServiceTests
{
    private ContactUsService _contactUsService;
    private Mock<IMediator> _mediatorMock;
    private IRepository<ContactUs> _repository;

    public ContactUsServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ContactUs>();
        _mediatorMock = new Mock<IMediator>();
        _contactUsService = new ContactUsService(_repository, _mediatorMock.Object);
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

        await DeleteOlderThan_RemovesOnlyOlder(repository, new ContactUsService(repository, _mediatorMock.Object));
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

    private static async Task Add(IRepository<ContactUs> repository, string fullName, DateTime createdOnUtc)
    {
        var contactUs = new ContactUs { FullName = fullName, Email = "anna@shop.com", Enquiry = "enquiry" };
        await repository.InsertAsync(contactUs);
        //the repository stamps the insert date, so the date is set afterwards
        contactUs.CreatedOnUtc = createdOnUtc;
        await repository.UpdateAsync(contactUs);
    }
}
