using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Mediator;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class MerchandiseReturnWorkflowServiceTests
{
    private Mock<IInventoryDocumentService> _inventoryDocumentService;
    private Mock<IMerchandiseReturnLabelService> _labelService;
    private Mock<IMediator> _mediator;
    private Mock<IMerchandiseReturnMessageProviderService> _messageProvider;
    private Mock<IMerchandiseReturnService> _merchandiseReturnService;
    private Order _order;
    private Mock<IOrderService> _orderService;
    private Mock<IProductReservationService> _productReservationService;
    private Mock<IProductService> _productService;
    private Mock<IResourceLock> _resourceLock;
    private Mock<IReturnShippingService> _returnShippingService;
    private MerchandiseReturnWorkflowService _service;
    private MerchandiseReturn? _stored;

    public MerchandiseReturnWorkflowServiceTests()
    {
        _order = new Order { Id = "o1", CustomerLanguageId = "customer-language" };
        _order.OrderItems.Add(new OrderItem { Id = "a", ProductId = "p1", Quantity = 5 });
        _stored = Return(MerchandiseReturnStatus.Pending);

        _merchandiseReturnService = new Mock<IMerchandiseReturnService>();
        _merchandiseReturnService.Setup(x => x.GetMerchandiseReturnById("r1")).ReturnsAsync(() => _stored);
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnReasons(It.IsAny<string>())).ReturnsAsync([]);
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnActions(It.IsAny<string>())).ReturnsAsync([]);
        _orderService = new Mock<IOrderService>();
        _orderService.Setup(x => x.GetOrderById("o1")).ReturnsAsync(_order);
        _mediator = new Mock<IMediator>();
        SetupReturnable(5);
        _resourceLock = new Mock<IResourceLock>();
        _resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        _inventoryDocumentService = new Mock<IInventoryDocumentService>();
        SetupReceived(false);
        _messageProvider = new Mock<IMerchandiseReturnMessageProviderService>();
        //no return method in the store: the return is sent back as it always was
        _returnShippingService = new Mock<IReturnShippingService>();
        SetupResolution(new ReturnShippingResolution());
        _labelService = new Mock<IMerchandiseReturnLabelService>();
        _productService = new Mock<IProductService>();
        SetupProduct(ManageInventoryMethod.ManageStock);
        _productReservationService = new Mock<IProductReservationService>();
        SetupOrderReturns(() => [_stored!]);

        _service = new MerchandiseReturnWorkflowService(_merchandiseReturnService.Object, _orderService.Object,
            _mediator.Object, _resourceLock.Object, _inventoryDocumentService.Object, _messageProvider.Object,
            _returnShippingService.Object, _labelService.Object, _productService.Object,
            _productReservationService.Object, NullLogger<MerchandiseReturnWorkflowService>.Instance);
    }

    private static MerchandiseReturn Return(MerchandiseReturnStatus status)
    {
        var merchandiseReturn = new MerchandiseReturn
            { Id = "r1", OrderId = "o1", MerchandiseReturnStatus = status };
        merchandiseReturn.MerchandiseReturnItems.Add(new MerchandiseReturnItem { OrderItemId = "a", Quantity = 2 });
        return merchandiseReturn;
    }

    private void SetupReturnable(int quantity)
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, int> { { "a", quantity } });
    }

    private void SetupProduct(ManageInventoryMethod manageInventory)
    {
        _productService.Setup(x => x.GetProductByIdIncludeArch("p1"))
            .ReturnsAsync(new Product { Id = "p1", ManageInventoryMethodId = manageInventory });
    }

    [TestMethod]
    public async Task CanMarkReceived_TrackedProductWithoutPostedReceipt_False()
    {
        //only a return receipt takes the goods of a product tracking stock in
        Assert.IsFalse(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted)));
    }

    [TestMethod]
    public async Task CanMarkReceived_ReceiptPosted_True()
    {
        SetupReceived(true);

        Assert.IsTrue(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted)));
    }

    [TestMethod]
    public async Task CanMarkReceived_ProductDoesNotTrackStock_True()
    {
        SetupProduct(ManageInventoryMethod.DontManageStock);

        Assert.IsTrue(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted)));
    }

    [TestMethod]
    public async Task CanMarkReceived_BundleOfProductsTrackingStock_False()
    {
        //a receipt takes a returned bundle in as its products
        SetupBundle(ManageInventoryMethod.ManageStock);

        Assert.IsFalse(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted)));
    }

    [TestMethod]
    public async Task CanMarkReceived_BundleOfProductsNotTrackingStock_True()
    {
        SetupBundle(ManageInventoryMethod.DontManageStock);

        Assert.IsTrue(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted)));
    }

    [TestMethod]
    public async Task CanMarkReceived_WithTheLoadedOrder_DoesNotReadItAgain()
    {
        Assert.IsFalse(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted), _order));
        _orderService.Verify(x => x.GetOrderById(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task CanMarkReceived_OrderNotFound_True()
    {
        //no order item names a product a receipt could book
        Assert.IsTrue(await _service.CanMarkReceived(Return(MerchandiseReturnStatus.Accepted), new()));
    }

    private void SetupBundle(ManageInventoryMethod bundledManageInventory)
    {
        var bundle = new Product { Id = "p1", ManageInventoryMethodId = ManageInventoryMethod.ManageStockByBundleProducts };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "p2", Quantity = 2 });
        _productService.Setup(x => x.GetProductByIdIncludeArch("p1")).ReturnsAsync(bundle);
        _productService.Setup(x => x.GetProductByIdIncludeArch("p2"))
            .ReturnsAsync(new Product { Id = "p2", ManageInventoryMethodId = bundledManageInventory });
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedWhereAReceiptTakesTheGoodsIn_RefusedAndNothingSaved()
    {
        //every caller, the API and the panel alike: only a return receipt makes such a return received
        _stored = Return(MerchandiseReturnStatus.Accepted);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.MerchandiseReturnStatus);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedOfProductNotTrackingStock_Changes()
    {
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupProduct(ManageInventoryMethod.DontManageStock);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));
        Assert.AreEqual(MerchandiseReturnStatus.Received, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedWithoutReturnReceipts_Changes()
    {
        //the vendor panel can post no receipt
        _stored = Return(MerchandiseReturnStatus.Accepted);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received, null, null, null, true));
        Assert.AreEqual(MerchandiseReturnStatus.Received, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedWithAPostedReceipt_Changes()
    {
        //the receipt was posted while the return was busy, so it did not mark the return: the staff finish it by hand
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReceived(true);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));
        Assert.AreEqual(MerchandiseReturnStatus.Received, _stored.MerchandiseReturnStatus);
    }

    private void SetupReceived(bool received)
    {
        _inventoryDocumentService.Setup(x => x.IsReturnReceived("r1")).ReturnsAsync(received);
    }

    private void SetupReservationProduct()
    {
        _productService.Setup(x => x.GetProductByIdIncludeArch("p1")).ReturnsAsync(new Product {
            Id = "p1", ProductTypeId = ProductType.Reservation, ManageInventoryMethodId = ManageInventoryMethod.DontManageStock
        });
    }

    private void SetupOrderReturns(Func<IEnumerable<MerchandiseReturn>> merchandiseReturns)
    {
        _merchandiseReturnService.Setup(x => x.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), "o1",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>()))
            .ReturnsAsync(() => new PagedList<MerchandiseReturn>(merchandiseReturns(), 0, int.MaxValue));
    }

    private static MerchandiseReturn OtherReturn(MerchandiseReturnStatus status, int quantity)
    {
        var merchandiseReturn = new MerchandiseReturn
            { Id = "r2", OrderId = "o1", MerchandiseReturnStatus = status };
        merchandiseReturn.MerchandiseReturnItems.Add(new MerchandiseReturnItem { OrderItemId = "a", Quantity = quantity });
        return merchandiseReturn;
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedItemBackInFull_FreesItsSlots()
    {
        _order.OrderItems.First().Quantity = 2;
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReservationProduct();

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));

        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId("a"), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedItemBackInPart_KeepsItsSlots()
    {
        //2 of 5 back: the customer keeps the rest of the item
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReservationProduct();

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));

        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_CompletedWithAnEarlierReceivedReturn_FreesTheSlotsOfTheItemBackInFull()
    {
        //3 received before and 2 refunded now: all 5 are back
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReservationProduct();
        var received = OtherReturn(MerchandiseReturnStatus.Received, 3);
        SetupOrderReturns(() => [received, _stored!]);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Completed));

        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId("a"), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_ReturnNotYetReceived_DoesNotCount()
    {
        //a pending return can still be rejected: its quantity is not back
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReservationProduct();
        var pending = OtherReturn(MerchandiseReturnStatus.Pending, 3);
        SetupOrderReturns(() => [pending, _stored!]);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Completed));

        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_ReceivedNotAReservation_ReadsNoReturns()
    {
        _order.OrderItems.First().Quantity = 2;
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupProduct(ManageInventoryMethod.DontManageStock);

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));

        _merchandiseReturnService.Verify(x => x.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>()), Times.Never);
        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_Accepted_KeepsTheSlots()
    {
        _order.OrderItems.First().Quantity = 2;

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted));

        _productReservationService.Verify(x => x.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_FreeingTheSlotsFails_StatusStaysSaved_AndMessageSent()
    {
        _order.OrderItems.First().Quantity = 2;
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReservationProduct();
        _productReservationService.Setup(x => x.CancelReservationsByOrderItemId("a"))
            .ThrowsAsync(new InvalidOperationException("db down"));

        Assert.IsNull(await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received));

        Assert.AreEqual(MerchandiseReturnStatus.Received, _stored.MerchandiseReturnStatus);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(It.IsAny<MerchandiseReturn>(),
            It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    private void SetupResolution(ReturnShippingResolution resolution)
    {
        _returnShippingService.Setup(x =>
                x.Resolve(It.IsAny<MerchandiseReturnSubmitRequest>(), It.IsAny<ReturnShippingChoice>()))
            .ReturnsAsync(resolution);
    }

    private void SetupShipping(string optionCode)
    {
        SetupResolution(new ReturnShippingResolution {
            ByVendor = new Dictionary<string, MerchandiseReturnShipping> { { "", Shipping(optionCode) } }
        });
    }

    private static MerchandiseReturnShipping Shipping(string optionCode)
    {
        return new MerchandiseReturnShipping {
            ProviderSystemName = "Carrier", OptionCode = optionCode, OptionName = "Parcel", Cost = 5,
            LabelStatus = ReturnLabelStatus.Pending,
            ProviderData = new Dictionary<string, string> { { "k", optionCode } }
        };
    }

    private List<MerchandiseReturn> RecordInserts()
    {
        var inserted = new List<MerchandiseReturn>();
        _merchandiseReturnService.Setup(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()))
            .Callback<MerchandiseReturn>(inserted.Add).Returns(Task.CompletedTask);
        return inserted;
    }

    private List<string> RecordLockRelease()
    {
        var steps = new List<string>();
        var held = new Mock<IAsyncDisposable>();
        held.Setup(x => x.DisposeAsync()).Callback(() => steps.Add("release")).Returns(ValueTask.CompletedTask);
        _resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(held.Object);
        return steps;
    }

    [TestMethod]
    public async Task ChangeStatus_AllowedTransition_SavesStatusAndSendsCustomerMessageInOrderLanguage()
    {
        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.IsNull(error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.Is<MerchandiseReturn>(r =>
            r.MerchandiseReturnStatus == MerchandiseReturnStatus.Accepted)), Times.Once);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            It.Is<MerchandiseReturn>(r => r.Id == "r1"), _order, "customer-language", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_AppendsHistoryEntry()
    {
        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.IsNull(error);
        Assert.IsNotNull(_stored);
        Assert.AreEqual(1, _stored.StatusHistory.Count);
        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.StatusHistory[0].Status);
        Assert.IsTrue(DateTime.UtcNow - _stored.StatusHistory[0].CreatedOnUtc < TimeSpan.FromMinutes(1));
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_Refused_NoHistoryEntry()
    {
        _stored = Return(MerchandiseReturnStatus.Received);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
        Assert.AreEqual(0, _stored.StatusHistory.Count);
    }

    [TestMethod]
    public async Task ChangeStatus_AllowedRefusesStoredStatus_NothingSaved()
    {
        //the customer saw it pending, but the staff accepted it in the meantime
        _stored = Return(MerchandiseReturnStatus.Accepted);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Cancelled, null, null,
            r => r.MerchandiseReturnStatus == MerchandiseReturnStatus.Pending);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.MerchandiseReturnStatus);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.IsAny<MerchandiseReturnNote>()),
            Times.Never);
        _labelService.Verify(x => x.CancelLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_AllowedTrue_Changes()
    {
        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Cancelled, null, null,
            r => r.MerchandiseReturnStatus == MerchandiseReturnStatus.Pending);

        Assert.IsNull(error);
        Assert.IsNotNull(_stored);
        Assert.AreEqual(MerchandiseReturnStatus.Cancelled, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_NotInTable_ReturnsStatusChangeNotAllowed_AndSavesNothing()
    {
        _stored = Return(MerchandiseReturnStatus.Completed);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            It.IsAny<MerchandiseReturn>(), It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_RefundUnderWay_ReturnsRefundInProgress_AndSavesNothing()
    {
        //the refund completes the return itself once the money went back
        _stored = Return(MerchandiseReturnStatus.Received);
        _stored.Refund = new MerchandiseReturnRefund { Amount = 10, CreatedOnUtc = DateTime.UtcNow };

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Completed);

        Assert.AreEqual(MerchandiseReturnErrors.RefundInProgress, error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_Refunded_CanBeCompleted()
    {
        _stored = Return(MerchandiseReturnStatus.Received);
        _stored.Refund = new MerchandiseReturnRefund { Amount = 10, RefundedOnUtc = DateTime.UtcNow };

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Completed);

        Assert.IsNull(error);
        Assert.AreEqual(MerchandiseReturnStatus.Completed, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_ReadsStoredStatus_NotTheCallersCopy()
    {
        //the page was loaded while the return was pending; it has been rejected since
        _stored = Return(MerchandiseReturnStatus.Rejected);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Received);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
    }

    [TestMethod]
    public async Task ChangeStatus_UnknownReturn_ReturnsNotFound()
    {
        _stored = null;

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.AreEqual(MerchandiseReturnErrors.NotFound, error);
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Rejected)]
    [DataRow(MerchandiseReturnStatus.Cancelled)]
    public async Task ChangeStatus_RejectWithReceivedGoods_ReturnsAlreadyReceived(MerchandiseReturnStatus status)
    {
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReceived(true);

        var error = await _service.ChangeStatus("r1", status);

        Assert.AreEqual(MerchandiseReturnErrors.AlreadyReceived, error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_ReopenWithoutQuantityLeft_ReturnsQuantityExceeded()
    {
        //another return took the quantity this one gave back when it was rejected
        _stored = Return(MerchandiseReturnStatus.Rejected);
        SetupReturnable(1);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.AreEqual(MerchandiseReturnErrors.QuantityExceeded, error);
        _mediator.Verify(x => x.Send(It.Is<GetReturnableQuantitiesQuery>(q => q.ForStaff && q.Order == _order),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_ReopenWithQuantityLeft_SavesPending()
    {
        _stored = Return(MerchandiseReturnStatus.Cancelled);
        SetupReturnable(2);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.IsNull(error);
        Assert.AreEqual(MerchandiseReturnStatus.Pending, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_RejectWithNote_InsertsCustomerVisibleNote_AndNoNoteAddedMessage()
    {
        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected, "Used item");

        Assert.IsNull(error);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.Is<MerchandiseReturnNote>(n =>
            n.MerchandiseReturnId == "r1" && n.Note == "Used item" && n.DisplayToCustomer &&
            !n.CreatedByCustomer)), Times.Once);
        _messageProvider.Verify(x => x.SendNewMerchandiseReturnNoteAddedCustomerMessage(
            It.IsAny<MerchandiseReturn>(), It.IsAny<MerchandiseReturnNote>(), It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_Rejected_SendsTheReason()
    {
        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected, "Worn out");

        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            It.IsAny<MerchandiseReturn>(), _order, "customer-language", "Worn out"), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_BlankNote_InsertsNoNote()
    {
        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected, "  ");

        //only the staff note of the change: nothing for the customer
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.Is<MerchandiseReturnNote>(n =>
            n.DisplayToCustomer)), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_Accept_InsertsStaffNoteNamingWhoChangedIt()
    {
        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted, changedBy: "john@shop.com");

        Assert.IsNull(error);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.Is<MerchandiseReturnNote>(n =>
            n.MerchandiseReturnId == "r1" && !n.DisplayToCustomer && !n.CreatedByCustomer &&
            n.Note == "Merchandise return status has been changed to Accepted by john@shop.com")), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_NoActor_StaffNoteNamesSystem()
    {
        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.Is<MerchandiseReturnNote>(n =>
            !n.DisplayToCustomer && n.Note == "Merchandise return status has been changed to Accepted by system")),
            Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_StaffNote_WrittenUnderTheLockAfterTheStatus()
    {
        var steps = RecordLockRelease();
        _merchandiseReturnService.Setup(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()))
            .Callback(() => steps.Add("status")).Returns(Task.CompletedTask);
        _merchandiseReturnService.Setup(x => x.InsertMerchandiseReturnNote(It.IsAny<MerchandiseReturnNote>()))
            .Callback(() => steps.Add("note")).Returns(Task.CompletedTask);

        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted, changedBy: "john@shop.com");

        CollectionAssert.AreEqual(new[] { "status", "note", "release" }, steps);
    }

    [TestMethod]
    public async Task ChangeStatus_Refused_InsertsNoNote()
    {
        _stored = Return(MerchandiseReturnStatus.Completed);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending, changedBy: "john@shop.com");

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, error);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.IsAny<MerchandiseReturnNote>()),
            Times.Never);
    }

    [TestMethod]
    public async Task MarkReceived_StaffNoteNamesThePoster()
    {
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReceived(true);

        await _service.MarkReceived("r1", "poster@shop.com");

        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturnNote(It.Is<MerchandiseReturnNote>(n =>
            !n.DisplayToCustomer &&
            n.Note == "Merchandise return status has been changed to Received by poster@shop.com")), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_HoldsTheOrdersQuantityLock()
    {
        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        _resourceLock.Verify(x => x.Acquire(
            It.Is<IEnumerable<string>>(k => k.Single() == "MerchandiseReturn:o1"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_LockTimeout_ReturnsBusy()
    {
        _resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException("MerchandiseReturn:o1"));

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.AreEqual(MerchandiseReturnErrors.Busy, error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task Update_DoesNotOverwriteStatusChangedMeanwhile()
    {
        //the form was loaded while the return was pending; it has been accepted since
        _stored = Return(MerchandiseReturnStatus.Accepted);

        var error = await _service.Update("r1", x =>
        {
            x.MerchandiseReturnStatus = MerchandiseReturnStatus.Pending;
            x.StaffNotes = "x";
        });

        Assert.IsNull(error);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.Is<MerchandiseReturn>(r =>
            r.MerchandiseReturnStatus == MerchandiseReturnStatus.Accepted && r.StaffNotes == "x")), Times.Once);
    }

    [TestMethod]
    public async Task Update_UnknownReturn_ReturnsNotFound()
    {
        _stored = null;

        Assert.AreEqual(MerchandiseReturnErrors.NotFound, await _service.Update("r1", _ => { }));
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Pending)]
    [DataRow(MerchandiseReturnStatus.Accepted)]
    public async Task MarkReceived_PendingOrAccepted_ChangesToReceived(MerchandiseReturnStatus status)
    {
        _stored = Return(status);
        SetupReceived(true);

        await _service.MarkReceived("r1");

        Assert.AreEqual(MerchandiseReturnStatus.Received, _stored.MerchandiseReturnStatus);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            _stored, _order, "customer-language", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Received)]
    [DataRow(MerchandiseReturnStatus.Completed)]
    [DataRow(MerchandiseReturnStatus.Rejected)]
    public async Task MarkReceived_OtherStatus_DoesNothing(MerchandiseReturnStatus status)
    {
        //a second receipt of the same return, or a return closed already
        _stored = Return(status);

        await _service.MarkReceived("r1");

        Assert.AreEqual(status, _stored.MerchandiseReturnStatus);
        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task MarkReceived_LockTimeout_DoesNotThrow_AndLeavesTheReturn()
    {
        //the receipt is posted already: a refusal is logged, not reported as a failed posting
        _stored = Return(MerchandiseReturnStatus.Accepted);
        _resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException("MerchandiseReturn:o1"));

        await _service.MarkReceived("r1");

        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_MessageFails_StatusStaysSaved_AndNoErrorReturned()
    {
        _messageProvider.Setup(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
                It.IsAny<MerchandiseReturn>(), It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("smtp"));

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.IsNull(error);
        Assert.IsNotNull(_stored);
        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.MerchandiseReturnStatus);
    }

    [TestMethod]
    public async Task ChangeStatus_OrderMissing_SavesStatus_AndSendsNoMessage()
    {
        _orderService.Setup(x => x.GetOrderById("o1")).ReturnsAsync((Order?)null);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.IsNull(error);
        Assert.IsNotNull(_stored);
        Assert.AreEqual(MerchandiseReturnStatus.Accepted, _stored.MerchandiseReturnStatus);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            It.IsAny<MerchandiseReturn>(), It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task MarkReceived_UnknownReturn_DoesNothing()
    {
        _stored = null;

        await _service.MarkReceived("r1");

        _merchandiseReturnService.Verify(x => x.UpdateMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    private MerchandiseReturnSubmitRequest SubmitRequest(params MerchandiseReturnSubmitItem[] items)
    {
        return new MerchandiseReturnSubmitRequest {
            Order = _order, StoreId = "s1", CustomerId = "c1", OwnerId = "owner", LanguageId = "l1",
            Comments = "comments", Items = items.ToList()
        };
    }

    private void TwoVendorOrder()
    {
        _order.OrderItems.Clear();
        _order.OrderItems.Add(new OrderItem { Id = "store-item", Quantity = 2 });
        _order.OrderItems.Add(new OrderItem { Id = "vendor-item", VendorId = "v1", Quantity = 2 });
        _order.OrderItems.Add(new OrderItem { Id = "store-item-2", VendorId = "", Quantity = 2 });
        _mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, int> { { "store-item", 2 }, { "vendor-item", 2 }, { "store-item-2", 2 } });
    }

    [TestMethod]
    public async Task Submit_ItemsOfTwoVendors_CreatesOneReturnPerVendor()
    {
        TwoVendorOrder();

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 2, null, null)));

        Assert.IsNull(result.Error);
        Assert.AreEqual(2, result.MerchandiseReturns.Count);
        var vendorReturn = result.MerchandiseReturns.Single(x => x.VendorId == "v1");
        Assert.AreEqual("vendor-item", vendorReturn.MerchandiseReturnItems.Single().OrderItemId);
        Assert.AreEqual(2, vendorReturn.MerchandiseReturnItems.Single().Quantity);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task Submit_StoreAndVendorItems_OneReturnEach()
    {
        //a null and an empty vendor are both the store's own items
        TwoVendorOrder();

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("store-item-2", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 1, null, null)));

        var storeReturn = result.MerchandiseReturns.Single(x => x.VendorId == "");
        CollectionAssert.AreEquivalent(new[] { "store-item", "store-item-2" },
            storeReturn.MerchandiseReturnItems.Select(x => x.OrderItemId).ToArray());
        Assert.AreEqual(2, result.MerchandiseReturns.Count);
    }

    [TestMethod]
    public async Task Submit_FillsTheReturnFromTheRequest()
    {
        _order.SeId = "se1";

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 2, null, null)));

        var merchandiseReturn = result.MerchandiseReturns.Single();
        Assert.AreEqual("s1", merchandiseReturn.StoreId);
        Assert.AreEqual("o1", merchandiseReturn.OrderId);
        Assert.AreEqual("c1", merchandiseReturn.CustomerId);
        Assert.AreEqual("owner", merchandiseReturn.OwnerId);
        Assert.AreEqual("se1", merchandiseReturn.SeId);
        Assert.AreEqual("comments", merchandiseReturn.CustomerComments);
        Assert.AreEqual(MerchandiseReturnStatus.Pending, merchandiseReturn.MerchandiseReturnStatus);
        //an ordinary return is no withdrawal from the contract
        Assert.IsFalse(merchandiseReturn.ContractWithdrawal);
    }

    [TestMethod]
    public async Task Submit_ContractWithdrawal_EveryReturnMarked()
    {
        TwoVendorOrder();
        var request = SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 1, null, null));
        request.ContractWithdrawal = true;

        var result = await _service.Submit(request);

        Assert.AreEqual(2, result.MerchandiseReturns.Count);
        Assert.IsTrue(result.MerchandiseReturns.All(x => x.ContractWithdrawal));
    }

    [TestMethod]
    public async Task Submit_StoresReasonIdAndActionId_AndTheNamesInTheRequestLanguage()
    {
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnReasons("s1"))
            .ReturnsAsync([
                new MerchandiseReturnReason {
                    Id = "rr1", Name = "Broken",
                    Locales = [new TranslationEntity { LanguageId = "l1", LocaleKey = "Name", LocaleValue = "Zepsuty" }]
                }
            ]);
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnActions("s1"))
            .ReturnsAsync([new MerchandiseReturnAction { Id = "ra1", Name = "Refund" }]);

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, "rr1", "ra1")));

        //the Ids say what was chosen, the names what the customer read
        var item = result.MerchandiseReturns.Single().MerchandiseReturnItems.Single();
        Assert.AreEqual("rr1", item.ReasonId);
        Assert.AreEqual("Zepsuty", item.ReasonForReturn);
        Assert.AreEqual("ra1", item.ActionId);
        Assert.AreEqual("Refund", item.RequestedAction);
    }

    [TestMethod]
    public async Task Submit_ReasonOrActionTheStoreDoesNotOffer_CountsAsNoneChosen()
    {
        //the ids of another store's reason and action, posted by hand: the store offers neither
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnReasons("s1")).ReturnsAsync([]);
        _merchandiseReturnService.Setup(x => x.GetAllMerchandiseReturnActions("s1")).ReturnsAsync([]);
        _merchandiseReturnService.Setup(x => x.GetMerchandiseReturnReasonById("other-store-reason"))
            .ReturnsAsync(new MerchandiseReturnReason { Id = "other-store-reason", Name = "Secret" });

        var result = await _service.Submit(SubmitRequest(
            new MerchandiseReturnSubmitItem("a", 1, "other-store-reason", "other-store-action")));

        var item = result.MerchandiseReturns.Single().MerchandiseReturnItems.Single();
        Assert.IsNull(item.ReasonId);
        Assert.AreEqual("not available", item.ReasonForReturn);
        Assert.IsNull(item.ActionId);
        //no action asked for: nothing to show
        Assert.AreEqual("", item.RequestedAction);
    }

    [TestMethod]
    public async Task Submit_QuantityAboveReturnable_CreatesNothing_ReturnsSubmitQuantityExceeded()
    {
        //another return took 3 of the 5 in the meantime: not a smaller return the customer did not ask for
        SetupReturnable(2);

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 5, null, null)));

        Assert.AreEqual(MerchandiseReturnErrors.SubmitQuantityExceeded, result.Error);
        Assert.AreEqual(0, result.MerchandiseReturns.Count);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task Submit_ItemNotInOrder_ReturnsSubmitQuantityExceeded()
    {
        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("other", 1, null, null)));

        Assert.AreEqual(MerchandiseReturnErrors.SubmitQuantityExceeded, result.Error);
    }

    [TestMethod]
    public async Task Submit_NoPositiveQuantity_ReturnsSubmitNothingToReturn()
    {
        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 0, null, null)));

        Assert.AreEqual(MerchandiseReturnErrors.SubmitNothingToReturn, result.Error);
        _resourceLock.Verify(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Submit_LockTimeout_ReturnsSubmitBusy()
    {
        _resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException("MerchandiseReturn:o1"));

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        Assert.AreEqual(MerchandiseReturnErrors.SubmitBusy, result.Error);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task Submit_ComputesReturnableOnce_WhileHoldingTheOrderLock()
    {
        //record when the lock is taken and let go, against the check and the inserts
        TwoVendorOrder();
        var steps = new List<string>();
        var held = new Mock<IAsyncDisposable>();
        held.Setup(x => x.DisposeAsync()).Callback(() => steps.Add("release")).Returns(ValueTask.CompletedTask);
        _resourceLock.Setup(x => x.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "MerchandiseReturn:o1"),
                It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("acquire")).ReturnsAsync(held.Object);
        _mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("check"))
            .ReturnsAsync(new Dictionary<string, int> { { "store-item", 2 }, { "vendor-item", 2 } });
        _merchandiseReturnService.Setup(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()))
            .Callback(() => steps.Add("insert")).Returns(Task.CompletedTask);

        await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 1, null, null)));

        CollectionAssert.AreEqual(new[] { "acquire", "check", "insert", "insert", "release" }, steps);
    }

    [TestMethod]
    public async Task Submit_SecondInsertFails_DeletesTheFirst_AndThrows()
    {
        //no return is left saved that no message told anyone about
        TwoVendorOrder();
        var inserts = 0;
        _merchandiseReturnService.Setup(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()))
            .Returns(() => ++inserts == 2 ? Task.FromException(new TimeoutException()) : Task.CompletedTask);

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => _service.Submit(SubmitRequest(
            new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 1, null, null))));

        _merchandiseReturnService.Verify(x => x.DeleteMerchandiseReturn(It.IsAny<MerchandiseReturn>()),
            Times.Exactly(2));
    }

    [TestMethod]
    public async Task Delete_WithReceivedGoods_ReturnsAlreadyReceived()
    {
        //deleting gives the quantity back to the customer, like rejecting does: not once the goods are in stock
        _stored = Return(MerchandiseReturnStatus.Accepted);
        SetupReceived(true);

        var error = await _service.Delete("r1");

        Assert.AreEqual(MerchandiseReturnErrors.AlreadyReceived, error);
        _merchandiseReturnService.Verify(x => x.DeleteMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Received)]
    [DataRow(MerchandiseReturnStatus.Completed)]
    public async Task Delete_ReceivedOrCompleted_ReturnsAlreadyReceived(MerchandiseReturnStatus status)
    {
        //marked received by hand, without a receipt: the goods are back all the same
        _stored = Return(status);

        var error = await _service.Delete("r1");

        Assert.AreEqual(MerchandiseReturnErrors.AlreadyReceived, error);
        _merchandiseReturnService.Verify(x => x.DeleteMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_HoldsQuantityLock_AndDeletes()
    {
        var error = await _service.Delete("r1");

        Assert.IsNull(error);
        _resourceLock.Verify(x => x.Acquire(
            It.Is<IEnumerable<string>>(k => k.Single() == "MerchandiseReturn:o1"), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.IsNotNull(_stored);
        _merchandiseReturnService.Verify(x => x.DeleteMerchandiseReturn(_stored), Times.Once);
    }

    private MerchandiseReturnSubmitRequest TwoVendorPreview()
    {
        TwoVendorOrder();
        var vendorShipping = Shipping("vendor-option");
        vendorShipping.Cost = 7;
        SetupResolution(new ReturnShippingResolution {
            ByVendor = new Dictionary<string, MerchandiseReturnShipping>
                { { "", Shipping("store-option") }, { "v1", vendorShipping } }
        });
        var request = SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 2, null, null));
        request.ReturnShipping = new ReturnShippingChoice { ProviderSystemName = "Carrier", OptionCode = "parcel" };
        return request;
    }

    [TestMethod]
    public async Task Preview_TwoVendors_TwoUnsavedReturnsWithTheirShipping()
    {
        var result = await _service.Preview(TwoVendorPreview());

        Assert.IsNull(result.Error);
        Assert.AreEqual(2, result.MerchandiseReturns.Count);
        var storeReturn = result.MerchandiseReturns.Single(x => x.VendorId == "");
        var vendorReturn = result.MerchandiseReturns.Single(x => x.VendorId == "v1");
        Assert.AreEqual("store-item", storeReturn.MerchandiseReturnItems.Single().OrderItemId);
        Assert.AreEqual(2, vendorReturn.MerchandiseReturnItems.Single().Quantity);
        Assert.IsNotNull(storeReturn.ReturnShipping);
        Assert.AreEqual(5, storeReturn.ReturnShipping.Cost);
        Assert.IsNotNull(vendorReturn.ReturnShipping);
        Assert.AreEqual(7, vendorReturn.ReturnShipping.Cost);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
        _resourceLock.Verify(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _labelService.Verify(x => x.CreateLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Preview_QuantityExceeded_Error()
    {
        SetupReturnable(1);

        var result = await _service.Preview(SubmitRequest(new MerchandiseReturnSubmitItem("a", 2, null, null)));

        Assert.AreEqual(MerchandiseReturnErrors.SubmitQuantityExceeded, result.Error);
        Assert.AreEqual(0, result.MerchandiseReturns.Count);
    }

    [TestMethod]
    public async Task Submit_SavesWhatPreviewBuilds()
    {
        var request = TwoVendorPreview();
        var preview = await _service.Preview(request);
        var inserted = RecordInserts();

        await _service.Submit(request);

        Assert.AreEqual(preview.MerchandiseReturns.Count, inserted.Count);
        foreach (var built in preview.MerchandiseReturns)
        {
            var saved = inserted.Single(x => x.VendorId == built.VendorId);
            Assert.IsNotNull(saved.ReturnShipping);
            Assert.IsNotNull(built.ReturnShipping);
            Assert.AreEqual(built.ReturnShipping.Cost, saved.ReturnShipping.Cost);
            CollectionAssert.AreEqual(
                built.MerchandiseReturnItems.Select(x => (x.OrderItemId, x.Quantity)).ToList(),
                saved.MerchandiseReturnItems.Select(x => (x.OrderItemId, x.Quantity)).ToList());
        }
    }

    [TestMethod]
    public async Task Submit_WithChoice_SetsSnapshotPerVendor()
    {
        TwoVendorOrder();
        var storeShipping = Shipping("store-option");
        var vendorShipping = Shipping("vendor-option");
        SetupResolution(new ReturnShippingResolution {
            ByVendor = new Dictionary<string, MerchandiseReturnShipping>
                { { "", storeShipping }, { "v1", vendorShipping } }
        });
        var inserted = RecordInserts();
        var request = SubmitRequest(new MerchandiseReturnSubmitItem("store-item", 1, null, null),
            new MerchandiseReturnSubmitItem("vendor-item", 1, null, null));
        request.ReturnShipping = new ReturnShippingChoice { ProviderSystemName = "Carrier", OptionCode = "parcel" };

        var result = await _service.Submit(request);

        Assert.IsNull(result.Error);
        Assert.AreEqual(2, result.MerchandiseReturns.Count);
        _returnShippingService.Verify(x => x.Resolve(request, request.ReturnShipping), Times.Once);
        //each return keeps a copy of its own: a change of one return's shipping is no change of another's
        var storeReturn = inserted.Single(x => x.VendorId == "");
        var vendorReturn = inserted.Single(x => x.VendorId == "v1");
        Assert.IsNotNull(storeReturn.ReturnShipping);
        Assert.AreEqual("store-option", storeReturn.ReturnShipping.OptionCode);
        Assert.IsNotNull(vendorReturn.ReturnShipping);
        Assert.AreEqual("vendor-option", vendorReturn.ReturnShipping.OptionCode);
        Assert.AreEqual("Carrier", vendorReturn.ReturnShipping.ProviderSystemName);
        Assert.AreEqual(ReturnLabelStatus.Pending, vendorReturn.ReturnShipping.LabelStatus);
        Assert.AreEqual(5, vendorReturn.ReturnShipping.Cost);
        Assert.AreNotSame(storeShipping, storeReturn.ReturnShipping);
        Assert.AreNotSame(vendorShipping, vendorReturn.ReturnShipping);
        Assert.AreNotSame(vendorShipping.ProviderData, vendorReturn.ReturnShipping.ProviderData);
        Assert.AreEqual("vendor-option", vendorReturn.ReturnShipping.ProviderData["k"]);
        _labelService.Verify(x => x.CreateLabel(storeReturn.Id), Times.Once);
        _labelService.Verify(x => x.CreateLabel(vendorReturn.Id), Times.Once);
    }

    [TestMethod]
    public async Task Submit_ShippingErrors_NothingSaved()
    {
        SetupResolution(new ReturnShippingResolution
            { Errors = [MerchandiseReturnErrors.SubmitReturnShippingChoose, "Pick a point"] });

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        //passed on as they are: a key is translated by the storefront, a provider's text is translated already
        CollectionAssert.AreEqual(new[] { MerchandiseReturnErrors.SubmitReturnShippingChoose, "Pick a point" },
            result.ShippingErrors.ToArray());
        Assert.AreEqual(0, result.MerchandiseReturns.Count);
        _resourceLock.Verify(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
        _labelService.Verify(x => x.CreateLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Submit_LabelCreatedAfterLockReleased()
    {
        //the label service takes the order's lock to save the label: called under it, it would wait for itself
        SetupShipping("parcel");
        var steps = RecordLockRelease();
        _merchandiseReturnService.Setup(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()))
            .Callback(() => steps.Add("insert")).Returns(Task.CompletedTask);
        _labelService.Setup(x => x.CreateLabel(It.IsAny<string>())).Callback(() => steps.Add("label"))
            .ReturnsAsync((string?)null);

        await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        CollectionAssert.AreEqual(new[] { "insert", "release", "label" }, steps);
    }

    [TestMethod]
    public async Task Submit_LabelFails_ReturnsStillCreated()
    {
        //the return is saved and its messages are sent; the label is created again later
        SetupShipping("parcel");
        _labelService.Setup(x => x.CreateLabel(It.IsAny<string>())).ThrowsAsync(new TimeoutException());

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        Assert.IsNull(result.Error);
        Assert.AreEqual(0, result.ShippingErrors.Count);
        Assert.AreEqual("parcel", result.MerchandiseReturns.Single().ReturnShipping?.OptionCode);
        _merchandiseReturnService.Verify(x => x.InsertMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Once);
        _merchandiseReturnService.Verify(x => x.DeleteMerchandiseReturn(It.IsAny<MerchandiseReturn>()), Times.Never);
    }

    [TestMethod]
    public async Task Submit_LabelCreated_ResultHoldsTheReturnAsSavedWithItsLabel()
    {
        //the messages the caller sends show the label the label service saved
        SetupShipping("parcel");
        var inserted = RecordInserts();
        var saved = new MerchandiseReturn {
            ReturnShipping = new MerchandiseReturnShipping
                { OptionCode = "parcel", LabelStatus = ReturnLabelStatus.Created, TrackingNumber = "T1" }
        };
        _merchandiseReturnService.Setup(x => x.GetMerchandiseReturnById(It.Is<string>(id => id != "r1")))
            .ReturnsAsync(saved);

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        Assert.AreSame(saved, result.MerchandiseReturns.Single());
        _merchandiseReturnService.Verify(x => x.GetMerchandiseReturnById(inserted.Single().Id), Times.Once);
    }

    [TestMethod]
    public async Task Submit_NoProviders_UnchangedFlow()
    {
        var inserted = RecordInserts();

        var result = await _service.Submit(SubmitRequest(new MerchandiseReturnSubmitItem("a", 1, null, null)));

        Assert.IsNull(result.Error);
        Assert.AreEqual(0, result.ShippingErrors.Count);
        Assert.IsNull(inserted.Single().ReturnShipping);
        Assert.AreSame(inserted.Single(), result.MerchandiseReturns.Single());
        _labelService.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Rejected)]
    [DataRow(MerchandiseReturnStatus.Cancelled)]
    public async Task ChangeStatus_Reject_CancelsCreatedLabel(MerchandiseReturnStatus status)
    {
        //cancelled with the carrier once the order's lock is let go, before the customer is told
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };
        var steps = RecordLockRelease();
        _labelService.Setup(x => x.CancelLabel("r1")).Callback(() => steps.Add("cancel")).Returns(Task.CompletedTask);
        _messageProvider.Setup(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
                It.IsAny<MerchandiseReturn>(), It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => steps.Add("message")).ReturnsAsync(1);

        var error = await _service.ChangeStatus("r1", status);

        Assert.IsNull(error);
        CollectionAssert.AreEqual(new[] { "release", "cancel", "message" }, steps);
    }

    [TestMethod]
    public async Task ChangeStatus_Reject_MessageSentWithTheReturnAsCancelled()
    {
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };
        var afterCancel = Return(MerchandiseReturnStatus.Rejected);
        afterCancel.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Cancelled };
        //the label service saves the cancelled label: the return is read again as stored then
        _labelService.Setup(x => x.CancelLabel("r1")).Callback(() => _stored = afterCancel)
            .Returns(Task.CompletedTask);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected);

        Assert.IsNull(error);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            It.Is<MerchandiseReturn>(r => r.ReturnShipping != null && r.ReturnShipping.LabelStatus == ReturnLabelStatus.Cancelled), _order,
            "customer-language", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_Reject_ReadAgainFails_MessageSentWithTheReturnInMemory()
    {
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };
        var inMemory = _stored;
        _labelService.Setup(x => x.CancelLabel("r1")).Callback(() =>
                _merchandiseReturnService.Setup(x => x.GetMerchandiseReturnById("r1"))
                    .ThrowsAsync(new TimeoutException()))
            .Returns(Task.CompletedTask);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected);

        Assert.IsNull(error);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            inMemory, _order, "customer-language", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task ChangeStatus_Reject_CancelFails_StatusStaysChanged_AndMessageSent()
    {
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };
        _labelService.Setup(x => x.CancelLabel("r1")).ThrowsAsync(new TimeoutException());

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected);

        Assert.IsNull(error);
        Assert.AreEqual(MerchandiseReturnStatus.Rejected, _stored.MerchandiseReturnStatus);
        _messageProvider.Verify(x => x.SendMerchandiseReturnStatusChangedCustomerMessage(
            _stored, _order, "customer-language", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    [DataRow(ReturnLabelStatus.NotRequired)]
    [DataRow(ReturnLabelStatus.Pending)]
    [DataRow(ReturnLabelStatus.Failed)]
    public async Task ChangeStatus_Reject_NoCreatedLabel_DoesNotCancel(ReturnLabelStatus labelStatus)
    {
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = labelStatus };

        await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected);

        _labelService.Verify(x => x.CancelLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_Accept_DoesNotCancel()
    {
        Assert.IsNotNull(_stored);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Accepted);

        Assert.IsNull(error);
        _labelService.Verify(x => x.CancelLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_RejectRefused_DoesNotCancel()
    {
        //the goods are back already: the return stays as it is, and so does its label
        _stored = Return(MerchandiseReturnStatus.Accepted);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Created };
        SetupReceived(true);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Rejected);

        Assert.AreEqual(MerchandiseReturnErrors.AlreadyReceived, error);
        _labelService.Verify(x => x.CancelLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ChangeStatus_ReopenWithCancelledLabel_ResetsLabelThenCreatesIt()
    {
        //the label was cancelled when the return was rejected: reopened, the customer needs a new one
        _stored = Return(MerchandiseReturnStatus.Rejected);
        _stored.ReturnShipping = new MerchandiseReturnShipping {
            LabelStatus = ReturnLabelStatus.Cancelled, LabelDownloadId = "old-label", TrackingNumber = "OLD",
            ReturnCode = "OLD-CODE"
        };
        var steps = new List<string>();
        Action<MerchandiseReturnShipping>? reset = null;
        Func<MerchandiseReturn, bool>? allowed = null;
        _labelService.Setup(x => x.UpdateShipping("r1", It.IsAny<Action<MerchandiseReturnShipping>>(),
                It.IsAny<Func<MerchandiseReturn, bool>>()))
            .Callback((string _, Action<MerchandiseReturnShipping> apply, Func<MerchandiseReturn, bool> check) =>
            {
                steps.Add("reset");
                reset = apply;
                allowed = check;
            })
            .ReturnsAsync((string?)null);
        _labelService.Setup(x => x.CreateLabel("r1")).Callback(() => steps.Add("create")).ReturnsAsync((string?)null);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.IsNull(error);
        CollectionAssert.AreEqual(new[] { "reset", "create" }, steps);
        Assert.IsNotNull(allowed);
        Assert.IsTrue(allowed(_stored));
        Assert.IsNotNull(reset);
        reset(_stored.ReturnShipping);
        Assert.AreEqual(ReturnLabelStatus.Pending, _stored.ReturnShipping.LabelStatus);
        Assert.IsNull(_stored.ReturnShipping.LabelDownloadId);
        Assert.IsNull(_stored.ReturnShipping.TrackingNumber);
        Assert.IsNull(_stored.ReturnShipping.ReturnCode);
    }

    [TestMethod]
    public async Task ChangeStatus_ReopenWithCancelledLabel_RejectedAgainMeanwhile_NoNewLabel()
    {
        _stored = Return(MerchandiseReturnStatus.Rejected);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Cancelled };
        _labelService.Setup(x => x.UpdateShipping("r1", It.IsAny<Action<MerchandiseReturnShipping>>(),
                It.IsAny<Func<MerchandiseReturn, bool>>()))
            .ReturnsAsync(MerchandiseReturnErrors.ShippingChangeNotAllowed);

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.IsNull(error);
        _labelService.Verify(x => x.CreateLabel(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    [DataRow(ReturnLabelStatus.NotRequired)]
    [DataRow(ReturnLabelStatus.Created)]
    public async Task ChangeStatus_ReopenWithoutCancelledLabel_LeavesLabel(ReturnLabelStatus labelStatus)
    {
        _stored = Return(MerchandiseReturnStatus.Cancelled);
        _stored.ReturnShipping = new MerchandiseReturnShipping { LabelStatus = labelStatus };

        var error = await _service.ChangeStatus("r1", MerchandiseReturnStatus.Pending);

        Assert.IsNull(error);
        _labelService.VerifyNoOtherCalls();
    }
}
