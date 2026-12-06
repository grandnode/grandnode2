using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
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
    private readonly Customer _customer = new() { Id = "c1", Email = "c1@example.com" };
    private Mock<ICurrencyService> _currencyService = null!;
    private Mock<IDocumentService> _documentService = null!;
    private Mock<IDocumentTypeService> _documentTypeService = null!;
    private Mock<IPriceFormatter> _priceFormatter = null!;

    [TestInitialize]
    public void Init()
    {
        _documentService = new Mock<IDocumentService>();
        _documentTypeService = new Mock<IDocumentTypeService>();
        _documentTypeService.Setup(x => x.GetAll()).ReturnsAsync(new List<DocumentType>());
        _currencyService = new Mock<ICurrencyService>();
        _priceFormatter = new Mock<IPriceFormatter>();
        _priceFormatter.Setup(x => x.FormatPrice(It.IsAny<double>(), It.IsAny<Currency>()))
            .Returns<double, Currency>((amount, currency) => $"{amount:0} {currency?.CurrencyCode}");
    }

    private Task<DocumentsModel> Handle(params Document[] documents)
    {
        _documentService.Setup(x => x.GetByCustomer(_customer, "s1", 0, 10))
            .ReturnsAsync(new PagedList<Document>(documents, 0, 10));
        var handler = new GetDocumentsHandler(_documentService.Object, _documentTypeService.Object,
            new DocumentSettings(), new Mock<IEnumTranslationService>().Object, _currencyService.Object,
            _priceFormatter.Object);
        return handler.Handle(new GetDocuments {
            Customer = _customer,
            Store = new Domain.Stores.Store { Id = "s1" },
            Language = new Language(),
            Command = new DocumentPagingModel { PageNumber = 1, PageSize = 10 }
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Handle_ListsTheDocumentsOfTheCustomerInTheCurrentStore()
    {
        //Arrange
        var documents = new PagedList<Document>([
            new Document { Id = "d1", Name = "first", Number = "1", CustomerId = "c1", Published = true },
            new Document { Id = "d2", Name = "second", Number = "2", CustomerId = "c1", Published = true }
        ], 1, 2, 3);
        _documentService.Setup(x => x.GetByCustomer(_customer, "s1", 1, 2)).ReturnsAsync(documents);
        var handler = new GetDocumentsHandler(_documentService.Object, _documentTypeService.Object,
            new DocumentSettings(), new Mock<IEnumTranslationService>().Object, _currencyService.Object,
            _priceFormatter.Object);

        //Act
        var model = await handler.Handle(new GetDocuments {
            Customer = _customer,
            Store = new Domain.Stores.Store { Id = "s1" },
            Language = new Language(),
            Command = new DocumentPagingModel { PageNumber = 2, PageSize = 2 }
        }, CancellationToken.None);

        //Assert
        CollectionAssert.AreEqual(new[] { "d1", "d2" }, model.DocumentList.Select(x => x.Id).ToArray());
        Assert.AreEqual(3, model.PagingContext.TotalItems);
    }

    [TestMethod]
    public async Task Handle_FormatsTheAmountsInTheCurrencyOfTheDocument()
    {
        //Arrange
        _currencyService.Setup(x => x.GetCurrencyByCode("EUR")).ReturnsAsync(new Currency { CurrencyCode = "EUR" });

        //Act
        var model = await Handle(new Document {
            Id = "d1", Name = "invoice", Number = "1", CurrencyCode = "EUR", TotalAmount = 120, OutstandAmount = 20
        });

        //Assert
        var document = model.DocumentList.Single();
        Assert.AreEqual("120 EUR", document.Amount);
        Assert.AreEqual(120, document.AmountValue);
        Assert.AreEqual("20 EUR", document.OutstandAmount);
        Assert.AreEqual(20, document.OutstandAmountValue);
        Assert.AreEqual("EUR", document.CurrencyCode);
    }

    [TestMethod]
    public async Task Handle_NoCurrencyCode_FormatsTheAmountsInThePrimaryStoreCurrency()
    {
        //Arrange
        _currencyService.Setup(x => x.GetPrimaryStoreCurrency()).ReturnsAsync(new Currency { CurrencyCode = "USD" });

        //Act
        var model = await Handle(new Document { Id = "d1", Name = "invoice", Number = "1", TotalAmount = 50 });

        //Assert
        Assert.AreEqual("50 USD", model.DocumentList.Single().Amount);
        _currencyService.Verify(x => x.GetCurrencyByCode(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_CurrencyCodeNotInTheStore_ShowsTheCodeOfTheDocument()
    {
        //Act
        var model = await Handle(new Document {
            Id = "d1", Name = "invoice", Number = "1", CurrencyCode = "CHF", TotalAmount = 50
        });

        //Assert
        Assert.AreEqual("50 CHF", model.DocumentList.Single().Amount);
        _currencyService.Verify(x => x.GetPrimaryStoreCurrency(), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ReadsTheDocumentTypesOnceForThePage()
    {
        //Arrange
        _documentTypeService.Setup(x => x.GetAll()).ReturnsAsync(new List<DocumentType> {
            new() { Id = "t1", Name = "Invoice" },
            new() { Id = "t2", Name = "Contract" }
        });

        //Act
        var model = await Handle(
            new Document { Id = "d1", Name = "first", Number = "1", DocumentTypeId = "t1" },
            new Document { Id = "d2", Name = "second", Number = "2", DocumentTypeId = "t2" },
            new Document { Id = "d3", Name = "third", Number = "3" },
            new Document { Id = "d4", Name = "fourth", Number = "4", DocumentTypeId = "deleted" });

        //Assert
        CollectionAssert.AreEqual(new[] { "Invoice", "Contract", null, null },
            model.DocumentList.Select(x => x.DocumentType).ToArray());
        _documentTypeService.Verify(x => x.GetAll(), Times.Once);
        _documentTypeService.Verify(x => x.GetById(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_NoDocuments_DoesNotReadTheDocumentTypes()
    {
        //Act
        var model = await Handle();

        //Assert
        Assert.AreEqual(0, model.DocumentList.Count);
        _documentTypeService.Verify(x => x.GetAll(), Times.Never);
    }

    [TestMethod]
    [DataRow("https://example.com/doc", "https://example.com/doc")]
    [DataRow("http://example.com/doc", "http://example.com/doc")]
    [DataRow("javascript:alert(1)", null)]
    [DataRow("data:text/html,<script>alert(1)</script>", null)]
    [DataRow("/relative/doc", null)]
    [DataRow(null, null)]
    public async Task Handle_PassesOnlyWebLinks(string? link, string? expected)
    {
        //Act
        var model = await Handle(new Document { Id = "d1", Name = "first", Number = "1", Link = link });

        //Assert
        Assert.AreEqual(expected, model.DocumentList.Single().Link);
    }
}
