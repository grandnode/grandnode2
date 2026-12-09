using Grand.Business.Common.Services.Security;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Security;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Handlers.Orders;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Orders;

/// <summary>
///     An order item of a product that sells a course links to the course once the order is paid
/// </summary>
[TestClass]
public class GetOrderDetailsHandlerCourseTests
{
    private readonly Course _course = new()
        { Id = "course1", Name = "course", SeName = "the-course", Published = true, ProductId = "p1" };
    private readonly CourseSettings _courseSettings = new();
    private readonly Customer _customer = new() { Id = "buyer" };
    private readonly Mock<IGroupService> _groupService = new();
    private readonly Order _order = new() { Id = "o1", CustomerId = "buyer", PaymentStatusId = PaymentStatus.Paid };
    private readonly GetOrderDetailsHandler _handler;

    public GetOrderDetailsHandlerCourseTests()
    {
        var product = new Product { Id = "p1", Name = "p", CourseId = "course1" };
        var productService = new Mock<IProductService>();
        productService.Setup(x => x.GetProductByIdIncludeArch("p1")).ReturnsAsync(product);
        var giftVoucherService = new Mock<IGiftVoucherService>();
        giftVoucherService.Setup(x => x.GetAllGiftVoucherUsageHistory(It.IsAny<string>()))
            .ReturnsAsync(new List<GiftVoucherUsageHistory>());
        var orderService = new Mock<IOrderService>();
        orderService.Setup(x => x.GetOrderNotes(It.IsAny<string>())).ReturnsAsync(new List<OrderNote>());
        _order.OrderItems.Add(new OrderItem { Id = "oi1", ProductId = "p1", Quantity = 1 });
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns("{0}");
        var courseService = new Mock<ICourseService>();
        courseService.Setup(x => x.GetById("course1")).ReturnsAsync(_course);

        _handler = new GetOrderDetailsHandler(new Mock<IDateTimeService>().Object, productService.Object,
            translation.Object, new Mock<IShipmentService>().Object,
            new Mock<IPaymentService>().Object, new Mock<IPaymentTransactionService>().Object,
            new Mock<IPriceFormatter>().Object, giftVoucherService.Object,
            orderService.Object, new Mock<IPictureService>().Object,
            new Mock<IOrderStatusService>().Object, new Mock<ICurrencyService>().Object,
            new Mock<IMediator>().Object, new CatalogSettings(), new OrderSettings(), new PdfSettings(),
            new TaxSettings(), new Mock<IEnumTranslationService>().Object, new Mock<IOrderApprovalService>().Object,
            new CustomerSettings(), new Mock<IHtmlSanitizationService>().Object,
            courseService.Object, _groupService.Object, _courseSettings,
            new AclService(new AccessControlConfig()));
    }

    private async Task<OrderDetailsModel.OrderItemModel> Item() =>
        (await _handler.Handle(new GetOrderDetails {
            Order = _order, Customer = _customer, Language = new Language { Id = "en" }
        }, CancellationToken.None)).Items.Single();

    [TestMethod]
    public async Task PaidOrder_LinksToTheCourse()
    {
        Assert.AreEqual("the-course", (await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task UnpaidOrder_NoLink()
    {
        _order.PaymentStatusId = PaymentStatus.Pending;

        Assert.IsNull((await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task UnpublishedCourse_NoLink()
    {
        _course.Published = false;

        Assert.IsNull((await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task CourseNoLongerSoldByTheProduct_NoLink()
    {
        _course.ProductId = "other";

        Assert.IsNull((await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task GuestLink_NoLink()
    {
        var model = await _handler.Handle(new GetOrderDetails {
            Order = _order, Customer = _customer, Language = new Language { Id = "en" }, GuestLink = true
        }, CancellationToken.None);

        Assert.IsNull(model.Items.Single().CourseSeName);
    }

    [TestMethod]
    public async Task CourseLimitedToAnotherCustomerGroup_NoLink()
    {
        _course.LimitedToGroups = true;
        _course.CustomerGroups.Add("vip");
        Assert.IsNull((await Item()).CourseSeName);

        _customer.Groups.Add("vip");
        Assert.AreEqual("the-course", (await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task CourseLimitedToAnotherStore_NoLink()
    {
        _order.StoreId = "s1";
        _course.LimitedToStores = true;
        _course.Stores.Add("s2");

        Assert.IsNull((await Item()).CourseSeName);
    }

    [TestMethod]
    public async Task Guest_NoLinkUnlessGuestsAreLetIn()
    {
        _groupService.Setup(x => x.IsGuest(_customer)).ReturnsAsync(true);
        Assert.IsNull((await Item()).CourseSeName);

        _courseSettings.AllowGuestsToAccessCourse = true;
        Assert.AreEqual("the-course", (await Item()).CourseSeName);
    }
}
