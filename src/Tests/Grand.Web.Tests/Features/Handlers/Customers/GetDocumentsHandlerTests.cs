using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Domain.Documents;
using Grand.Domain.Localization;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Handlers.Customers;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Models.Customer;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Document = Grand.Domain.Documents.Document;

namespace Grand.Web.Tests.Features.Handlers.Customers;

[TestClass]
public class GetDocumentsHandlerTests
{
    [TestMethod]
    public async Task Handle_ListsTheDocumentsOfTheCustomerInTheCurrentStore()
    {
        //Arrange
        var customer = new Customer { Id = "c1", Email = "c1@example.com" };
        var documents = new PagedList<Document>([
            new Document { Id = "d1", Name = "first", Number = "1", CustomerId = "c1", Published = true },
            new Document { Id = "d2", Name = "second", Number = "2", CustomerId = "c1", Published = true }
        ], 1, 2, 3);
        var documentService = new Mock<IDocumentService>();
        documentService.Setup(x => x.GetByCustomer(customer, "s1", 1, 2)).ReturnsAsync(documents);
        var handler = new GetDocumentsHandler(documentService.Object, new Mock<IDocumentTypeService>().Object,
            new DocumentSettings(), new Mock<IEnumTranslationService>().Object);

        //Act
        var model = await handler.Handle(new GetDocuments {
            Customer = customer,
            Store = new Domain.Stores.Store { Id = "s1" },
            Language = new Language(),
            Command = new DocumentPagingModel { PageNumber = 2, PageSize = 2 }
        }, CancellationToken.None);

        //Assert
        CollectionAssert.AreEqual(new[] { "d1", "d2" }, model.DocumentList.Select(x => x.Id).ToArray());
        Assert.AreEqual(3, model.PagingContext.TotalItems);
    }
}
