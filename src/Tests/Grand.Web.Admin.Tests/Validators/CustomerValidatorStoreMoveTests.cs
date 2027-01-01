using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Customers;
using Grand.Web.AdminShared.Validators.Customers;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

/// <summary>
///     Moving a customer to another store: with per-store identity the e-mail has to be free there, even when
///     the e-mail itself is not edited.
/// </summary>
[TestClass]
public class CustomerValidatorStoreMoveTests
{
    private const string AlreadyExists = "Account.EmailUsernameErrors.EmailAlreadyExists";
    private const string Email = "customer@example.com";

    private readonly Mock<ICustomerService> _customerService = new();
    private readonly CustomerConfig _customerConfig = new() { RegisterCustomersPerStore = true };

    private CustomerValidator Validator()
    {
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(t => t.GetResource(It.IsAny<string>())).Returns<string>(k => k);
        var group = new Mock<IGroupService>();
        group.Setup(g => g.GetAllCustomerGroups(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<CustomerGroup>());
        group.Setup(g => g.IsAdmin(It.IsAny<Customer>())).ReturnsAsync(true);
        var work = new Mock<IWorkContext>();
        work.Setup(w => w.CurrentCustomer).Returns(new Customer { Id = "admin" });
        var context = new Mock<IContextAccessor>();
        context.Setup(c => c.WorkContext).Returns(work.Object);

        return new CustomerValidator(new List<IValidatorConsumer<CustomerModel>>(), translation.Object,
            new Mock<ICountryService>().Object, context.Object, _customerService.Object, group.Object,
            new CustomerSettings(), _customerConfig, new Mock<IAdminDataScope<Customer>>().Object);
    }

    private void Existing(string storeId) =>
        _customerService.Setup(c => c.GetCustomerById("c1"))
            .ReturnsAsync(new Customer { Id = "c1", Email = Email, StoreId = storeId });

    private void AccountIn(string storeId, string id) =>
        _customerService.Setup(c => c.GetCustomerByEmail(Email, storeId))
            .ReturnsAsync(new Customer { Id = id, Email = Email, StoreId = storeId });

    private async Task<bool> SaveIsRefused(string storeId)
    {
        var result = await Validator().ValidateAsync(new CustomerModel { Id = "c1", Email = Email, StoreId = storeId });
        return result.Errors.Any(e => e.ErrorMessage == AlreadyExists);
    }

    [TestMethod]
    public async Task Move_ToAStoreWhereTheEmailIsTaken_IsRefused()
    {
        Existing("store-a");
        AccountIn("store-b", "c2");

        Assert.IsTrue(await SaveIsRefused("store-b"));
    }

    [TestMethod]
    public async Task Move_ToAStoreWhereTheEmailIsFree_IsAccepted()
    {
        Existing("store-a");

        Assert.IsFalse(await SaveIsRefused("store-b"));
    }

    [TestMethod]
    [DataRow("store-a", "store-a")]
    [DataRow("", null)]
    public async Task SameStore_UnchangedEmail_IsNotLookedUp(string stored, string? posted)
    {
        //an unrelated edit of an account is never blocked by an address it already has
        Existing(stored);
        AccountIn(posted!, "c2");

        Assert.IsFalse(await SaveIsRefused(posted!));
        _customerService.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Move_WithoutPerStoreIdentity_IsNotLookedUp()
    {
        //the e-mail is unique across stores, so the store does not matter to it
        _customerConfig.RegisterCustomersPerStore = false;
        Existing("store-a");
        AccountIn("store-b", "c2");

        Assert.IsFalse(await SaveIsRefused("store-b"));
        _customerService.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
