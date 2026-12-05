using Grand.Business.Marketing.Services.Documents;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Documents;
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
        _documentService = new DocumentService(_documentRepositoryMock.Object, _mediatorMock.Object);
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
        var service = new DocumentService(new MongoDBRepositoryTest<Document>(), _mediatorMock.Object);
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
        var service = new DocumentService(new MongoDBRepositoryTest<Document>(), _mediatorMock.Object);
        await service.Insert(new Document { Name = "other", CustomerId = "customer2" });
        await service.Insert(new Document { Name = "none" });

        //Act
        var result = await service.GetAll(customerId: "customer1");

        //Assert
        Assert.IsEmpty(result);
    }
}