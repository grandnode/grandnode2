using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Customers;
using Grand.Domain.Documents;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Documents;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class DocumentViewModelServiceTests
{
    private Mock<ICustomerService> _customerServiceMock;
    private Mock<IDocumentService> _documentServiceMock;
    private DocumentViewModelService _service;

    public DocumentViewModelServiceTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg => cfg.AddProfile<DocumentProfile>()));

        _customerServiceMock = new Mock<ICustomerService>();
        _documentServiceMock = new Mock<IDocumentService>();
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("jan@example.com", It.IsAny<string>()))
            .ReturnsAsync(new Customer { Id = "c1", Email = "jan@example.com" });

        _service = new DocumentViewModelService(
            _documentServiceMock.Object,
            new Mock<IDocumentTypeService>().Object,
            _customerServiceMock.Object,
            new Mock<IOrderService>().Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<IProductService>().Object,
            new Mock<IShipmentService>().Object,
            new Mock<IMerchandiseReturnService>().Object,
            new Mock<ICategoryService>().Object,
            new Mock<ICollectionService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ISalesEmployeeService>().Object,
            new Mock<IDownloadService>().Object);
    }

    [TestMethod]
    public async Task InsertDocument_MixedCaseEmail_StoredLowercaseAndCustomerResolved()
    {
        var document = await _service.InsertDocument(new DocumentModel { CustomerEmail = "Jan@Example.com" });

        Assert.AreEqual("jan@example.com", document.CustomerEmail);
        Assert.AreEqual("c1", document.CustomerId);
        _documentServiceMock.Verify(d => d.Insert(It.Is<Document>(x =>
            x.CustomerEmail == "jan@example.com" && x.CustomerId == "c1")), Times.Once);
    }

    [TestMethod]
    public async Task InsertDocument_EmailWithSurroundingSpaces_StoredTrimmedAndCustomerResolved()
    {
        var document = await _service.InsertDocument(new DocumentModel { CustomerEmail = " Jan@Example.com " });

        Assert.AreEqual("jan@example.com", document.CustomerEmail);
        Assert.AreEqual("c1", document.CustomerId);
    }

    [TestMethod]
    public async Task InsertDocument_NoEmail_NoCustomer()
    {
        var document = await _service.InsertDocument(new DocumentModel { CustomerId = "c9" });

        Assert.AreEqual(string.Empty, document.CustomerId);
        _customerServiceMock.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateDocument_MixedCaseEmail_StoredLowercaseAndCustomerResolved()
    {
        var document = await _service.UpdateDocument(new Document { Id = "d1" },
            new DocumentModel { Id = "d1", CustomerEmail = "Jan@Example.com" });

        Assert.AreEqual("jan@example.com", document.CustomerEmail);
        Assert.AreEqual("c1", document.CustomerId);
    }
}
