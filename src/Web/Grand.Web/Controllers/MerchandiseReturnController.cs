using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.SharedKernel.Attributes;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Startup;
using Grand.Web.Extensions;
using Grand.Web.Services;
using Grand.Web.Features.Models.Common;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Common;
using Grand.Web.Models.Orders;
using Grand.Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Grand.Web.Common.Localization;
using System.Globalization;

namespace Grand.Web.Controllers;

[DenySystemAccount]
[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class MerchandiseReturnController : BasePublicController
{
    #region Constructors

    public MerchandiseReturnController(
        IMerchandiseReturnService merchandiseReturnService,
        IPickupPointService pickupPointService,
        IOrderService orderService,
        IContextAccessor contextAccessor,
        IGroupService groupService,
        IRequestTranslationService translationService,
        IMediator mediator,
        IMerchandiseReturnLabelService merchandiseReturnLabelService,
        IDownloadService downloadService,
        AddressSettings addressSettings,
        OrderSettings orderSettings,
        IMerchandiseReturnWorkflowService merchandiseReturnWorkflowService,
        IGuestOrderGrantService guestOrderGrantService,
        ICountryService countryService)
    {
        _merchandiseReturnService = merchandiseReturnService;
        _pickupPointService = pickupPointService;
        _orderService = orderService;
        _contextAccessor = contextAccessor;
        _groupService = groupService;
        _translationService = translationService;
        _mediator = mediator;
        _merchandiseReturnLabelService = merchandiseReturnLabelService;
        _downloadService = downloadService;
        _addressSettings = addressSettings;
        _orderSettings = orderSettings;
        _merchandiseReturnWorkflowService = merchandiseReturnWorkflowService;
        _guestOrderGrantService = guestOrderGrantService;
        _countryService = countryService;
    }

    #endregion

    #region Fields

    private const int MaxTrackingNumberLength = 100;

    /// <summary>
    ///     The acknowledgement of a saved withdrawal, carried over the redirect to the page that shows it
    /// </summary>
    private const string WithdrawalResultKey = "grand.withdrawal.result";

    private readonly IMerchandiseReturnService _merchandiseReturnService;
    private readonly IPickupPointService _pickupPointService;
    private readonly IOrderService _orderService;
    private readonly IContextAccessor _contextAccessor;
    private readonly IGroupService _groupService;
    private readonly IRequestTranslationService _translationService;
    private readonly IMediator _mediator;
    private readonly IMerchandiseReturnLabelService _merchandiseReturnLabelService;
    private readonly IDownloadService _downloadService;
    private readonly AddressSettings _addressSettings;
    private readonly OrderSettings _orderSettings;
    private readonly IMerchandiseReturnWorkflowService _merchandiseReturnWorkflowService;
    private readonly IGuestOrderGrantService _guestOrderGrantService;
    private readonly ICountryService _countryService;

    #endregion

    #region Utilities

    private async Task PrepareModelAddress(AddressModel addressModel, Address? address, Customer customer)
    {
        var countries =
            await _countryService.GetAllCountries(_contextAccessor.WorkContext.WorkingLanguage.Id, _contextAccessor.StoreContext.CurrentStore.Id);
        addressModel = await _mediator.Send(new GetAddressModel {
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Customer = customer,
            Model = addressModel,
            Address = address,
            ExcludeProperties = true,
            PrePopulateWithCustomerFields = true,
            LoadCountries = () => countries
        });
    }

    /// <summary>
    ///     An order is returned through the store it was placed in: a customer whose account every store shares
    ///     would otherwise show the order to the staff of another store
    /// </summary>
    private bool OfCurrentStore(Order order)
    {
        return order.StoreId == _contextAccessor.StoreContext.CurrentStore.Id;
    }

    private async Task<Address?> PrepareAddress(MerchandiseReturnModel model, Customer customer)
    {
        var address = new Address();
        if (!_orderSettings.MerchandiseReturns_AllowToSpecifyPickupAddress) return address;

        if (!string.IsNullOrEmpty(model.PickupAddressId))
        {
            address = customer.Addresses.FirstOrDefault(a => a.Id == model.PickupAddressId);
        }
        else
        {
            var customAttributes = await _mediator.Send(new GetParseCustomAddressAttributes
                { SelectedAttributes = model.MerchandiseReturnNewAddress.SelectedAttributes });
            address = model.MerchandiseReturnNewAddress.ToEntity(customer, _addressSettings);
            model.NewAddressPreselected = true;
            address.Attributes = customAttributes;
        }

        return address;
    }

    /// <summary>
    ///     The guest of an order placed without an account, when the browser holds the grant a link sent to the
    ///     order's e-mail address left for it; null otherwise
    /// </summary>
    private async Task<Customer?> GrantedGuest(Order? order)
    {
        if (!_guestOrderGrantService.ReturnsAllowed)
            return null;

        return await _guestOrderGrantService.GrantedGuest(order,
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore.Id);
    }

    /// <summary>
    ///     An order placed in the current store and the customer acting on it: the current customer when it is theirs,
    ///     the order's guest under a grant; nulls otherwise
    /// </summary>
    private async Task<(Order? Order, Customer? Customer)> CustomerOrder(string? orderId)
    {
        var order = await _orderService.GetOrderById(orderId);
        if (order == null || !OfCurrentStore(order))
            return (null, null);

        var (customer, guestLink) = await _guestOrderGrantService.OrderCustomer(order,
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore.Id);
        return customer != null && (!guestLink || _guestOrderGrantService.ReturnsAllowed)
            ? (order, customer)
            : (null, null);
    }

    /// <summary>
    ///     A return, its order placed in the current store and the customer acting on it: the current customer when it
    ///     is theirs, the order's guest under a grant; nulls otherwise
    /// </summary>
    private async Task<(MerchandiseReturn? Return, Order? Order, Customer? Customer)> CustomerMerchandiseReturn(
        string merchandiseReturnId)
    {
        var merchandiseReturn = await _merchandiseReturnService.GetMerchandiseReturnById(merchandiseReturnId);
        if (merchandiseReturn == null)
            return (null, null, null);

        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        var order = await _orderService.GetOrderById(merchandiseReturn.OrderId);
        if (await merchandiseReturn.Access(customer, _groupService) && order != null &&
            await order.Access(customer, _groupService) &&
            OfCurrentStore(order))
            return (merchandiseReturn, order, customer);

        var guest = await GrantedGuest(order);
        return guest != null ? (merchandiseReturn, order, guest) : (null, null, null);
    }

    /// <summary>
    ///     The customer acting on an order of the current store who may withdraw from it without a link: the visitor
    ///     when it is theirs, the order's guest under a grant; null otherwise. Not bound to merchandise returns being
    ///     enabled
    /// </summary>
    private async Task<Customer?> WithdrawalCustomer(Order? order)
    {
        if (order == null || order.Deleted || !OfCurrentStore(order))
            return null;

        var (customer, _) = await _guestOrderGrantService.OrderCustomer(order,
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore.Id);
        return customer;
    }

    /// <summary>
    ///     The withdrawal a token carries and its order of the current store; nulls when the token is not valid or the
    ///     order is gone
    /// </summary>
    private async Task<(Order? Order, ContractWithdrawalLink? Link)> WithdrawalOfToken(string? token,
        IContractWithdrawalLinkService contractWithdrawalLinkService)
    {
        var link = contractWithdrawalLinkService.Read(token, _contextAccessor.StoreContext.CurrentStore.Id);
        var order = link != null ? await _orderService.GetOrderById(link.OrderId) : null;
        return order == null || order.Deleted || !OfCurrentStore(order) ? (null, null) : (order, link);
    }

    /// <summary>
    ///     The summary to confirm: what the withdrawal covers, or that it cancels an order nothing of which was shipped
    ///     yet, with the token the confirmation posts. The form again, with the reason, when nothing is left to withdraw
    ///     from
    /// </summary>
    private async Task<IActionResult> WithdrawalSummary(Order order, string name, string email, string token)
    {
        var cancelsOrder = await _mediator.Send(new IsContractWithdrawalCancellation { Order = order });
        var quantity = cancelsOrder
            ? 0
            : (await _mediator.Send(new GetReturnableQuantitiesQuery { Order = order })).Values.Sum();
        if (!cancelsOrder && quantity <= 0)
        {
            Error(_translationService.GetResource("MerchandiseReturns.Withdrawal.NotAvailable"));
            return RedirectToRoute("ContractWithdrawal");
        }

        return View("ContractWithdrawalConfirm", new ContractWithdrawalModel {
            OrderNumber = order.OrderNumber.ToString(CultureInfo.InvariantCulture),
            Email = email,
            Name = name,
            Quantity = quantity,
            CancelsOrder = cancelsOrder,
            Token = token
        });
    }

    /// <summary>
    ///     The text of an error of a label or tracking number change: a key of MerchandiseReturnErrors, whose
    ///     storefront resource goes without the "Orders." prefix of the panels' keys
    /// </summary>
    private string LabelErrorText(string error)
    {
        const string panelPrefix = "Orders.";
        return _translationService.GetResource(error.StartsWith(panelPrefix, StringComparison.Ordinal)
            ? error[panelPrefix.Length..]
            : error);
    }

    /// <summary>
    ///     The fields posted with the form, of which the chosen return method's form is read
    /// </summary>
    private IDictionary<string, string> PostedForm()
    {
        return Request.HasFormContentType
            ? Request.Form.ToDictionary(x => x.Key, x => x.Value.ToString())
            : new Dictionary<string, string>();
    }

    /// <summary>
    ///     The photos posted with the form, by the order item each "photos.{orderItemId}" field names
    /// </summary>
    private IDictionary<string, IList<IFormFile>> PostedPhotos()
    {
        const string prefix = "photos.";
        if (!Request.HasFormContentType)
            return new Dictionary<string, IList<IFormFile>>();

        return Request.Form.Files
            .Where(x => x.Name.StartsWith(prefix, StringComparison.Ordinal) && x.Name.Length > prefix.Length)
            .GroupBy(x => x.Name[prefix.Length..])
            .ToDictionary(x => x.Key, x => (IList<IFormFile>)x.ToList());
    }

    #endregion

    #region Methods

    [HttpGet]
    public virtual async Task<IActionResult> CustomerMerchandiseReturns()
    {
        if (await _groupService.IsRegistered(_contextAccessor.WorkContext.CurrentCustomer))
            return View(await _mediator.Send(new GetMerchandiseReturns {
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Currency = _contextAccessor.WorkContext.WorkingCurrency
            }));

        //a guest who came with a return link sees the returns of that order
        var grantedOrderId =
            _guestOrderGrantService.GrantedOrderId(_contextAccessor.StoreContext.CurrentStore.Id);
        var order = grantedOrderId != null ? await _orderService.GetOrderById(grantedOrderId) : null;
        var guest = await GrantedGuest(order);
        if (order == null || guest == null)
            return Challenge();

        var model = await _mediator.Send(new GetMerchandiseReturns {
            Customer = guest,
            OrderId = order.Id,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Currency = _contextAccessor.WorkContext.WorkingCurrency
        });
        model.Guest = true;
        if (await _mediator.Send(new IsMerchandiseReturnAllowedQuery { Order = order }))
            model.ReturnOrderId = order.Id;

        return View(model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> MerchandiseReturn(string orderId)
    {
        var (order, customer) = await CustomerOrder(orderId);
        if (order == null || customer == null)
            return Challenge();

        if (!await _mediator.Send(new IsMerchandiseReturnAllowedQuery { Order = order }))
            return RedirectToRoute("HomePage");

        var model = await _mediator.Send(new GetMerchandiseReturn {
            Order = order,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Customer = customer
        });
        return View(model);
    }

    [HttpPost]
    [RequestSizeLimit(MerchandiseReturnUploads.MaxSubmitRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MerchandiseReturnUploads.MaxSubmitRequestBytes)]
    public virtual async Task<IActionResult> MerchandiseReturn(MerchandiseReturnModel model)
    {
        var (order, customer) = await CustomerOrder(model.OrderId);
        if (order == null || customer == null)
            return Challenge();

        //what is left to return is checked once, when the return is saved
        if (!_orderSettings.MerchandiseReturnsEnabled || order.Deleted)
            return RedirectToRoute("HomePage");

        var address = await PrepareAddress(model, customer);

        if (ModelState.IsValid)
        {
            var result = await _mediator.Send(new MerchandiseReturnSubmitCommand {
                Address = address, Model = model, Order = order, Customer = customer, Form = PostedForm(),
                Photos = PostedPhotos()
            });
            if (result.Error == null && result.ShippingErrors.Count == 0)
            {
                //one return for each vendor of the items
                model.Result = string.Join("<br />", result.MerchandiseReturns.Select(x => string.Format(
                    _translationService.GetResource("MerchandiseReturns.Submitted"), x.ReturnNumber,
                    Url.Link("MerchandiseReturnDetails", new { merchandiseReturnId = x.Id }))));
                model.OrderNumber = order.OrderNumber;
                model.OrderCode = order.Code;
                return View(model);
            }

            //e.g. another return took the quantity in the meantime
            if (result.Error != null)
                ModelState.AddModelError("", _translationService.GetResource(result.Error));
            //resource keys, or texts the provider translated already, which are shown as they are
            foreach (var error in result.ShippingErrors)
                ModelState.AddModelError("", _translationService.GetResource(error,
                    _contextAccessor.WorkContext.WorkingLanguage.Id, error));
        }

        var returnModel = await _mediator.Send(new GetMerchandiseReturn {
            Order = order,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Customer = customer
        });
        returnModel.Error = string.Join(", ",
            ModelState.Keys.SelectMany(k => ModelState[k]!.Errors).Select(m => m.ErrorMessage).ToArray());
        returnModel.Comments = model.Comments;
        returnModel.PickupDate = model.PickupDate;
        returnModel.NewAddressPreselected = model.NewAddressPreselected;
        returnModel.MerchandiseReturnNewAddress = model.MerchandiseReturnNewAddress;
        if (returnModel.NewAddressPreselected || _orderSettings.MerchandiseReturns_AllowToSpecifyPickupAddress)
            await PrepareModelAddress(model.MerchandiseReturnNewAddress, address, customer);

        return View(returnModel);
    }

    [HttpGet]
    public virtual async Task<IActionResult> MerchandiseReturnDetails(string merchandiseReturnId)
    {
        var (merchandiseReturn, order, _) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (merchandiseReturn == null || order == null)
            return Challenge();

        var model = await _mediator.Send(new GetMerchandiseReturnDetails {
            Order = order,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            MerchandiseReturn = merchandiseReturn
        });
        model.Guest = !await _groupService.IsRegistered(_contextAccessor.WorkContext.CurrentCustomer);

        return View(model);
    }

    /// <summary>
    ///     The return methods the customer can choose for the quantities, reasons and actions chosen in the form
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnShippingOffers(string orderId,
        MerchandiseReturnModel model)
    {
        var (order, customer) = await CustomerOrder(orderId);
        if (order == null || customer == null)
            return NotFound("The order was not found.");

        if (!_orderSettings.MerchandiseReturnsEnabled)
            return Json(Array.Empty<ReturnShippingOfferModel>());

        var offers = await _mediator.Send(new GetMerchandiseReturnShippingOffers {
            Order = order,
            Model = model,
            PickupAddress = await PrepareAddress(model, customer),
            Customer = customer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            FormUrl = (routeName, values) => Url.RouteUrl(routeName, new RouteValueDictionary(values)) ?? ""
        });
        return Json(offers);
    }

    /// <summary>
    ///     The refund the form comes to with the return method chosen in it, before it is submitted
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnEstimate(string orderId, MerchandiseReturnModel model)
    {
        var (order, customer) = await CustomerOrder(orderId);
        if (order == null || customer == null)
            return NotFound("The order was not found.");

        if (!_orderSettings.MerchandiseReturnsEnabled)
            return Json(new MerchandiseReturnEstimateModel());

        var estimate = await _mediator.Send(new GetMerchandiseReturnEstimate {
            Order = order,
            Model = model,
            PickupAddress = await PrepareAddress(model, customer),
            Customer = customer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Form = PostedForm()
        });
        return Json(estimate);
    }

    /// <summary>
    ///     The label of a return, to print and stick on the parcel
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> MerchandiseReturnLabel(string merchandiseReturnId)
    {
        var (merchandiseReturn, _, _) = await CustomerMerchandiseReturn(merchandiseReturnId);
        var shipping = merchandiseReturn?.ReturnShipping;
        //only while the parcel is still to be sent: a rejected or cancelled return's label may stay created when
        //the carrier did not cancel it
        if (!merchandiseReturn.CustomerSendsBack() || shipping?.LabelStatus != ReturnLabelStatus.Created ||
            string.IsNullOrEmpty(shipping.LabelDownloadId))
            return NotFound("The label was not found.");

        var download = await _downloadService.GetDownloadById(shipping.LabelDownloadId);
        if (download?.DownloadBinary == null)
            return NotFound("The label was not found.");

        return File(download.DownloadBinary,
            string.IsNullOrEmpty(download.ContentType) ? "application/octet-stream" : download.ContentType,
            download.Filename + download.Extension);
    }

    /// <summary>
    ///     The document to put in the parcel with the items, in the working language, while they are still to be sent
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> MerchandiseReturnPdf(string merchandiseReturnId,
        [FromServices] IPdfService pdfService)
    {
        var (merchandiseReturn, order, _) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (!merchandiseReturn.CustomerPrintsDocument() || order == null)
            return NotFound("The return was not found.");

        using var stream = new MemoryStream();
        await pdfService.PrintMerchandiseReturnToPdf(stream, merchandiseReturn, order,
            _contextAccessor.WorkContext.WorkingLanguage.Id, HttpContext.RequestAborted);
        return File(stream.ToArray(), "application/pdf", $"return_{merchandiseReturn.ReturnNumber}.pdf");
    }

    /// <summary>
    ///     The tracking number of a parcel the customer sends themselves
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnTrackingNumber(string merchandiseReturnId,
        string? trackingNumber)
    {
        var (merchandiseReturn, _, _) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (!merchandiseReturn.CustomerEntersTrackingNumber())
            return NotFound("The return was not found.");

        trackingNumber = trackingNumber?.Trim();
        if (trackingNumber?.Length > MaxTrackingNumberLength)
            trackingNumber = trackingNumber[..MaxTrackingNumberLength];

        var error = await _merchandiseReturnLabelService.UpdateShipping(merchandiseReturn.Id,
            shipping => shipping.TrackingNumber = string.IsNullOrEmpty(trackingNumber) ? null : trackingNumber,
            //checked again on the return as stored: the staff may have received it since
            stored => stored.CustomerEntersTrackingNumber());
        if (error != null)
            Error(LabelErrorText(error));

        return RedirectToRoute("MerchandiseReturnDetails", new { merchandiseReturnId = merchandiseReturn.Id });
    }

    /// <summary>
    ///     Asks the provider again for a label it failed to create
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnRetryLabel(string merchandiseReturnId)
    {
        var (merchandiseReturn, _, _) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (merchandiseReturn?.ReturnShipping == null)
            return NotFound("The return was not found.");

        //a click that came after the label was created has nothing left to do
        if (merchandiseReturn.ReturnShipping.LabelStatus != ReturnLabelStatus.Created)
        {
            var error = merchandiseReturn.CustomerRetriesLabel()
                ? await _merchandiseReturnLabelService.CreateLabel(merchandiseReturn.Id)
                : MerchandiseReturnErrors.LabelNotAllowed;
            if (error != null)
                Error(LabelErrorText(error));
        }

        return RedirectToRoute("MerchandiseReturnDetails", new { merchandiseReturnId = merchandiseReturn.Id });
    }

    /// <summary>
    ///     Cancels a return the store has not answered yet: its quantity can be returned again and its label is
    ///     cancelled with the carrier, as when the staff cancel it
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnCancel(string merchandiseReturnId)
    {
        var (merchandiseReturn, _, customer) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (merchandiseReturn == null)
            return NotFound("The return was not found.");

        //pending as stored, under the lock: the staff may have accepted it since the page was loaded
        var error = await _merchandiseReturnWorkflowService.ChangeStatus(merchandiseReturn.Id,
            MerchandiseReturnStatus.Cancelled, null, "customer " + (customer?.Email ?? customer?.Id),
            stored => stored.MerchandiseReturnStatus == MerchandiseReturnStatus.Pending);
        if (error == null)
            Success(_translationService.GetResource("MerchandiseReturns.Cancel.Done"));
        else
            Error(_translationService.GetResource(error == MerchandiseReturnErrors.Busy
                ? MerchandiseReturnErrors.SubmitBusy
                : "MerchandiseReturns.Cancel.NotAllowed"));

        return RedirectToRoute("MerchandiseReturnDetails", new { merchandiseReturnId = merchandiseReturn.Id });
    }

    /// <summary>
    ///     A message of the customer to the store about the return, with an image when they add one
    /// </summary>
    [HttpPost]
    public virtual async Task<IActionResult> MerchandiseReturnAddNote(string merchandiseReturnId, string note,
        IFormFile? file)
    {
        var (merchandiseReturn, order, customer) = await CustomerMerchandiseReturn(merchandiseReturnId);
        if (merchandiseReturn == null || order == null || customer == null)
            return NotFound("The return was not found.");

        var error = await _mediator.Send(new InsertMerchandiseReturnNoteCommand {
            MerchandiseReturn = merchandiseReturn,
            Order = order,
            Note = note,
            File = file,
            Customer = customer,
            Host = _contextAccessor.StoreContext.CurrentHost
        });
        if (error == null)
            Success(_translationService.GetResource("MerchandiseReturns.Notes.Added"));
        else
            Error(_translationService.GetResource(error));

        return RedirectToRoute("MerchandiseReturnDetails", new { merchandiseReturnId = merchandiseReturn.Id });
    }

    /// <summary>
    ///     The withdrawal from the contract: the order's number, the e-mail address it was placed with and the
    ///     customer's name. A customer who comes from one of their orders finds it filled in
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> ContractWithdrawal(string? orderId)
    {
        if (!_orderSettings.ContractWithdrawalEnabled)
            return RedirectToRoute("HomePage");

        var model = new ContractWithdrawalModel();
        if (string.IsNullOrEmpty(orderId))
            return View(model);

        //only an order the visitor may open already: another's stays empty, as when no order was named
        var order = await _orderService.GetOrderById(orderId);
        var customer = await WithdrawalCustomer(order);
        if (order == null || customer == null)
            return View(model);

        model.OrderNumber = order.OrderNumber.ToString(CultureInfo.InvariantCulture);
        model.Email = string.IsNullOrEmpty(order.BillingAddress?.Email)
            ? order.CustomerEmail
            : order.BillingAddress.Email;
        var billingName = $"{order.BillingAddress?.FirstName} {order.BillingAddress?.LastName}".Trim();
        model.Name = string.IsNullOrEmpty(billingName) ? customer.GetFullName() : billingName;
        return View(model);
    }

    /// <summary>
    ///     The first step of the withdrawal: the order named is looked up. The visitor who may open it already sees the
    ///     summary to confirm; anyone else gets the link to it in the order's mailbox, and the same answer whether an
    ///     order matched or not. Shares the guest order page's limit: both guess an order's number and address
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(GrandCommonStartup.GuestOrderRateLimitPolicy)]
    public virtual async Task<IActionResult> ContractWithdrawal(ContractWithdrawalModel model,
        [FromServices] IContractWithdrawalLinkService contractWithdrawalLinkService)
    {
        if (!_orderSettings.ContractWithdrawalEnabled)
            //with a body: an empty 404 of a POST is re-executed as a POST of the not-found page
            return NotFound("The page was not found.");

        if (!ModelState.IsValid)
            return View(model);

        var name = model.Name!.Trim();
        var email = model.Email!.Trim();
        var order = await _mediator.Send(new GetContractWithdrawalOrder {
            OrderNumber = model.OrderNumber,
            Email = email,
            StoreId = _contextAccessor.StoreContext.CurrentStore.Id
        });
        if (order != null && await WithdrawalCustomer(order) != null)
            return await WithdrawalSummary(order, name, email, contractWithdrawalLinkService.Token(order, name, email));

        if (order != null)
            await _mediator.Send(new SendContractWithdrawalLinkCommand {
                Order = order,
                Name = name,
                Email = email,
                Host = _contextAccessor.StoreContext.CurrentHost
            });

        model.Result = _translationService.GetResource("MerchandiseReturns.Withdrawal.LinkSent");
        //the fields render what was posted unless the posted values are dropped as well
        ModelState.Clear();
        model.OrderNumber = null;
        model.Email = null;
        model.Name = null;
        return View(model);
    }

    /// <summary>
    ///     The link of the e-mail: the summary of the withdrawal it carries, to confirm
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> ContractWithdrawalConfirm(string? token,
        [FromServices] IContractWithdrawalLinkService contractWithdrawalLinkService)
    {
        if (!_orderSettings.ContractWithdrawalEnabled)
            return RedirectToRoute("HomePage");

        var (order, link) = await WithdrawalOfToken(token, contractWithdrawalLinkService);
        if (order == null || link == null)
        {
            Error(_translationService.GetResource("MerchandiseReturns.Withdrawal.InvalidLink"));
            return RedirectToRoute("ContractWithdrawal");
        }

        return await WithdrawalSummary(order, link.Name, link.Email, token!);
    }

    /// <summary>
    ///     The second step of the withdrawal: the order, the name and the address come from the token of the summary.
    ///     An order nothing of which was shipped yet is cancelled; otherwise one return of everything still returnable
    ///     is saved. Either is acknowledged by e-mail. The result is a redirect, so reloading the page does not withdraw
    ///     again
    /// </summary>
    [HttpPost]
    [ActionName("ContractWithdrawalConfirm")]
    [EnableRateLimiting(GrandCommonStartup.GuestOrderRateLimitPolicy)]
    public virtual async Task<IActionResult> ContractWithdrawalConfirmSubmit([FromForm] string? token,
        [FromServices] IContractWithdrawalLinkService contractWithdrawalLinkService)
    {
        if (!_orderSettings.ContractWithdrawalEnabled)
            return NotFound("The page was not found.");

        var (order, link) = await WithdrawalOfToken(token, contractWithdrawalLinkService);
        if (order == null || link == null)
        {
            Error(_translationService.GetResource("MerchandiseReturns.Withdrawal.InvalidLink"));
            return RedirectToRoute("ContractWithdrawal");
        }

        //an order cancelled already falls through to the return, which finds nothing to take
        if (await _mediator.Send(new ContractWithdrawalCancelCommand
                { Order = order, Name = link.Name, Email = link.Email }))
        {
            TempData[WithdrawalResultKey] = string.Format(
                _translationService.GetResource("MerchandiseReturns.Withdrawal.Cancelled"),
                order.OrderNumber.ToString(CultureInfo.InvariantCulture));
            return RedirectToRoute("ContractWithdrawalDone");
        }

        var result = await _mediator.Send(new ContractWithdrawalCommand {
            Order = order,
            Name = link.Name,
            Email = link.Email,
            LanguageId = _contextAccessor.WorkContext.WorkingLanguage.Id,
            Host = _contextAccessor.StoreContext.CurrentHost
        });
        if (result.Error != null || result.MerchandiseReturns.Count == 0)
        {
            //e.g. another return took the quantity since the summary was shown
            Error(_translationService.GetResource(result.Error ?? MerchandiseReturnErrors.SubmitNothingToReturn));
            return RedirectToRoute("ContractWithdrawal");
        }

        TempData[WithdrawalResultKey] = string.Format(
            _translationService.GetResource("MerchandiseReturns.Withdrawal.Done"),
            order.OrderNumber.ToString(CultureInfo.InvariantCulture));
        return RedirectToRoute("ContractWithdrawalDone");
    }

    /// <summary>
    ///     The acknowledgement shown once the withdrawal is saved; reloading it shows it again
    /// </summary>
    [HttpGet]
    public virtual IActionResult ContractWithdrawalDone()
    {
        if (TempData.Peek(WithdrawalResultKey) is not string result)
            return RedirectToRoute("ContractWithdrawal");

        return View("ContractWithdrawalConfirm", new ContractWithdrawalModel { Result = result });
    }

    /// <summary>
    ///     The form of the "return in store" option: the pickup points of the current store to leave the items at
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> InStoreReturnPoints()
    {
        var points = await _pickupPointService.LoadActivePickupPoints(_contextAccessor.StoreContext.CurrentStore.Id);
        var model = new List<MerchandiseReturnInStorePointModel>();
        foreach (var point in points)
            model.Add(new MerchandiseReturnInStorePointModel {
                Id = point.Id,
                Name = point.Name,
                Address = await MerchandiseReturnShippingExtensions.AddressLine(_countryService, point.Address)
            });
        return PartialView("Partials/InStorePoints", model);
    }

    #endregion
}