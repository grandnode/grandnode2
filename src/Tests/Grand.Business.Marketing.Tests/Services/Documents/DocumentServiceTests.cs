using Grand.Business.Marketing.Services.Documents;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Documents;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Documents;

[TestClass]
public class DocumentServiceTests
{
    private Mock<IRepository<Document>> _documentRepositoryMock;
    private DocumentService _documentService;
    private Mock<IMediator> _mediatorMock;

    public DocumentServiceTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _documentRepositoryMock = new Mock<IRepository<Document>>();
        _documentService = new DocumentService(_documentRepositoryMock.Object, _mediatorMock.Object,
            new AccessControlConfig());
    }

    [TestMethod]
    public async Task DeleteDocument_NullArgument_ThrowException()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _documentService.Delete(null!),
            "document");
    }

    [TestMethod]
    public async Task DeleteDocument_ValidArgument()
    {
        await _documentService.Delete(new Document());
        _documentRepositoryMock.Verify(c => c.DeleteAsync(It.IsAny<Document>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Document>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task GetDocumentById()
    {
        await _documentService.GetById("id");
        _documentRepositoryMock.Verify(c => c.GetByIdAsync(It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task InsertDocument_NullArgument_ThrowException()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _documentService.Insert(null!),
            "document");
    }

    [TestMethod]
    public async Task InsertDocument_ValidArgument()
    {
        await _documentService.Insert(new Document());
        _documentRepositoryMock.Verify(c => c.InsertAsync(It.IsAny<Document>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Document>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task UpdateDocument_ValidArgument()
    {
        await _documentService.Update(new Document());
        _documentRepositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Document>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Document>>(), default), Times.Once);
    }

    [TestMethod]
    public void UpdateDocument_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _documentService.Update(null!), "document");
    }

    [TestMethod]
    public async Task GetAll_CustomerId_ReturnsOnlyDocumentsOfThatCustomer()
    {
        //Arrange
        var service = new DocumentService(new MongoDBRepositoryTest<Document>(), _mediatorMock.Object,
            new AccessControlConfig());
        await service.Insert(new Document { Name = "first", CustomerId = "customer1" });
        await service.Insert(new Document { Name = "second", CustomerId = "customer1" });
        await service.Insert(new Document { Name = "other", CustomerId = "customer2" });
        await service.Insert(new Document { Name = "none" });

        //Act
        var result = await service.GetAll(customerId: "customer1");

        //Assert
        Assert.HasCount(2, result);
        Assert.IsTrue(result.All(x => x.CustomerId == "customer1"));
    }

    [TestMethod]
    public async Task GetAll_CustomerIdWithoutDocuments_ReturnsEmptyList()
    {
        //Arrange
        var service = new DocumentService(new MongoDBRepositoryTest<Document>(), _mediatorMock.Object,
            new AccessControlConfig());
        await service.Insert(new Document { Name = "other", CustomerId = "customer2" });
        await service.Insert(new Document { Name = "none" });

        //Act
        var result = await service.GetAll(customerId: "customer1");

        //Assert
        Assert.IsEmpty(result);
    }

    private static async Task<DocumentService> ServiceWith(params Document[] documents)
    {
        var repository = new MongoDBRepositoryTest<Document>();
        foreach (var document in documents)
            await repository.InsertAsync(document);
        return new DocumentService(repository, new Mock<IMediator>().Object, new AccessControlConfig());
    }

    private static Document Published(string name, string customerId = "c1", int displayOrder = 0)
    {
        return new Document {
            Name = name, Number = name, CustomerId = customerId, Published = true, DisplayOrder = displayOrder
        };
    }

    [TestMethod]
    public async Task GetByCustomer_ReturnsOnlyPublishedDocumentsOfTheCustomer()
    {
        //Arrange
        var unpublished = Published("unpublished");
        unpublished.Published = false;
        var emailOnly = Published("email-only", "");
        emailOnly.CustomerEmail = "c1@example.com";
        var service = await ServiceWith(Published("own"), Published("other", "c2"), unpublished, emailOnly);
        var customer = new Customer { Id = "c1", Email = "c1@example.com" };

        //Act
        var result = await service.GetByCustomer(customer, "s1");

        //Assert
        Assert.HasCount(1, result);
        Assert.AreEqual("own", result[0].Name);
        Assert.AreEqual(1, result.TotalCount);
    }

    [TestMethod]
    public async Task GetByCustomer_LeavesOutDocumentsOfOtherStores()
    {
        //Arrange
        var thisStore = Published("this-store");
        thisStore.LimitedToStores = true;
        thisStore.Stores = ["s1"];
        var otherStore = Published("other-store");
        otherStore.LimitedToStores = true;
        otherStore.Stores = ["s2"];
        var service = await ServiceWith(Published("all-stores"), thisStore, otherStore);

        //Act
        var result = await service.GetByCustomer(new Customer { Id = "c1" }, "s1");

        //Assert
        CollectionAssert.AreEquivalent(new[] { "all-stores", "this-store" }, result.Select(x => x.Name).ToArray());
    }

    [TestMethod]
    public async Task GetByCustomer_LeavesOutDocumentsOfOtherCustomerGroups()
    {
        //Arrange
        var vip = Published("vip");
        vip.LimitedToGroups = true;
        vip.CustomerGroups = ["vip"];
        var wholesale = Published("wholesale");
        wholesale.LimitedToGroups = true;
        wholesale.CustomerGroups = ["wholesale"];
        var service = await ServiceWith(Published("all-groups"), vip, wholesale);
        var customer = new Customer { Id = "c1", Groups = { "registered", "vip" } };

        //Act
        var result = await service.GetByCustomer(customer, "s1");

        //Assert
        CollectionAssert.AreEquivalent(new[] { "all-groups", "vip" }, result.Select(x => x.Name).ToArray());
    }

    [TestMethod]
    public async Task GetByCustomer_OrdersByDisplayOrderAndPagesInTheDatabase()
    {
        //Arrange
        var unpublished = Published("unpublished");
        unpublished.Published = false;
        var service = await ServiceWith(Published("third", displayOrder: 3), unpublished,
            Published("first", displayOrder: 1), Published("second", displayOrder: 2));
        var customer = new Customer { Id = "c1" };

        //Act
        var firstPage = await service.GetByCustomer(customer, "s1", 0, 2);
        var secondPage = await service.GetByCustomer(customer, "s1", 1, 2);

        //Assert
        CollectionAssert.AreEqual(new[] { "first", "second" }, firstPage.Select(x => x.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "third" }, secondPage.Select(x => x.Name).ToArray());
        Assert.AreEqual(3, firstPage.TotalCount);
        Assert.AreEqual(2, firstPage.TotalPages);
    }
}