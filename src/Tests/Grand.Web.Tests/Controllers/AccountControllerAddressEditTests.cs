using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Controllers;
using Grand.Web.Models.Common;
using Grand.Web.Models.Customer;
using Grand.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class AccountControllerAddressEditTests
{
    private readonly Customer _customer;
    private readonly Mock<ICustomerService> _customerService = new();
    private readonly AccountController _controller;

    public AccountControllerAddressEditTests()
    {
        var home = new Address { Id = "home", CountryId = "PL" };
        _customer = new Customer { Id = "buyer", ShippingAddress = home };
        _customer.Addresses.Add(home);
        _customer.Addresses.Add(new Address { Id = "office", CountryId = "PL" });

        var work = new Mock<IWorkContext>();
        work.Setup(w => w.CurrentCustomer).Returns(_customer);
        var store = new Mock<IStoreContext>();
        store.Setup(s => s.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(c => c.WorkContext).Returns(work.Object);
        context.Setup(c => c.StoreContext).Returns(store.Object);

        _controller = new AccountController(new Mock<IGrandAuthenticationService>().Object,
            new Mock<IRequestTranslationService>().Object, context.Object, _customerService.Object,
            new Mock<IGroupService>().Object, new Mock<ICustomerManagerService>().Object,
            new Mock<ICountryService>().Object, new Mock<IMediator>().Object,
            new Mock<ICustomerMessageProviderService>().Object, new CaptchaSettings(), new CustomerSettings(),
            new Mock<IGuestOrderGrantService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [TestMethod]
    public async Task AddressEdit_ShippingAddressMovedAbroad_DropsTheRateOfTheOldAddress()
    {
        await _controller.AddressEdit(
            new CustomerAddressEditModel { Address = new AddressModel { Id = "home", CountryId = "US" } },
            new AddressSettings());

        Assert.AreEqual("US", _customer.ShippingAddress!.CountryId);
        _customerService.Verify(s => s.ResetCheckoutData(_customer, "s1", false, false, false, true, false),
            Times.Once);
    }

    [TestMethod]
    public async Task AddressEdit_AnotherAddress_KeepsTheShippingRate()
    {
        await _controller.AddressEdit(
            new CustomerAddressEditModel { Address = new AddressModel { Id = "office", CountryId = "US" } },
            new AddressSettings());

        _customerService.Verify(s => s.ResetCheckoutData(It.IsAny<Customer>(), It.IsAny<string>(),
            It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
    }
}
