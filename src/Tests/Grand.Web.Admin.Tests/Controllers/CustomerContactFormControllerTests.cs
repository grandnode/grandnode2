using Grand.Domain.Customers;
using Grand.Web.Admin.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Messages;
using Grand.Web.Common.DataSource;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class CustomerContactFormControllerTests : CustomerControllerTestsBase<CustomerContactFormController>
{
    private Mock<ICustomerContactFormViewModelService> _contactFormViewModelServiceMock = null!;

    protected override CustomerContactFormController CreateController()
    {
        _contactFormViewModelServiceMock = new Mock<ICustomerContactFormViewModelService>();
        _contactFormViewModelServiceMock.Setup(v => v.PrepareContactFormModel("c1", 1, 10)).ReturnsAsync(([], 0));
        return new CustomerContactFormController(CustomerServiceMock.Object, _contactFormViewModelServiceMock.Object,
            ScopeMock.Object);
    }

    [TestMethod]
    public async Task ContactFormList_CustomerInScope_CallsService()
    {
        SetupAuthorizedCustomer("c1");

        await Controller.ContactFormList(new DataSourceRequest { Page = 1, PageSize = 10 }, "c1");

        _contactFormViewModelServiceMock.Verify(v => v.PrepareContactFormModel("c1", 1, 10), Times.Once);
    }

    [TestMethod]
    public async Task ContactFormList_CustomerOutsideTheScope_ReturnsEmpty()
    {
        CustomerServiceMock.Setup(s => s.GetCustomerById("c1")).ReturnsAsync(new Customer { Id = "c1" });

        await Controller.ContactFormList(new DataSourceRequest { Page = 1, PageSize = 10 }, "c1");

        _contactFormViewModelServiceMock.VerifyNoOtherCalls();
    }
}
