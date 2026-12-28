using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.SharedKernel.Attributes;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Filters;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Products;
using Grand.Web.Services;
using Microsoft.AspNetCore.Mvc;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Grand.Web.Common.Localization;

namespace Grand.Web.Controllers;

[DenySystemAccount]
[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class DownloadController : BasePublicController
{
    private readonly CustomerSettings _customerSettings;
    private readonly IDownloadService _downloadService;
    private readonly IMerchandiseReturnService _merchandiseReturnService;
    private readonly IOrderService _orderService;
    private readonly IProductService _productService;
    private readonly IRequestTranslationService _translationService;
    private readonly IContextAccessor _contextAccessor;
    private readonly IGroupService _groupService;
    private readonly IGuestOrderGrantService _guestOrderGrantService;

    public DownloadController(IDownloadService downloadService,
        IProductService productService,
        IOrderService orderService,
        IMerchandiseReturnService merchandiseReturnService,
        IContextAccessor contextAccessor,
        IRequestTranslationService translationService,
        CustomerSettings customerSettings,
        IGroupService groupService,
        IGuestOrderGrantService guestOrderGrantService)
    {
        _downloadService = downloadService;
        _productService = productService;
        _orderService = orderService;
        _merchandiseReturnService = merchandiseReturnService;
        _contextAccessor = contextAccessor;
        _translationService = translationService;
        _customerSettings = customerSettings;
        _groupService = groupService;
        _guestOrderGrantService = guestOrderGrantService;
    }

    [HttpGet]
    public virtual async Task<IActionResult> Sample(string productId, [FromServices] IMediator mediator)
    {
        //a product the customer may not see answers the same as a missing one
        var product = await mediator.Send(new GetStorefrontProduct { ProductId = productId });
        if (product == null)
            return NotFound();

        if (!product.HasSampleDownload)
            return Content("Product doesn't have a sample download.");

        var download = await _downloadService.GetDownloadById(product.SampleDownloadId);
        if (download == null)
            return Content("Sample download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : product.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    /// <summary>
    ///     Whether the current customer may open the order's files: it is theirs, or the browser holds the grant the
    ///     link sent to the order's e-mail left for it
    /// </summary>
    private async Task<bool> OrderAccess(Order order)
    {
        var (customer, _) = await _guestOrderGrantService.OrderCustomer(order,
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore.Id);
        return customer != null;
    }

    /// <summary>
    ///     Whether the file was uploaded with the order the browser holds a grant for, whose page links it
    /// </summary>
    private async Task<bool> GrantedOrderUpload(Guid downloadGuid)
    {
        var storeId = _contextAccessor.StoreContext.CurrentStore.Id;
        var orderId = _guestOrderGrantService.GrantedOrderId(storeId);
        var order = orderId != null ? await _orderService.GetOrderById(orderId) : null;
        //GrantedGuest answers no order with no guest
        if (order == null ||
            await _guestOrderGrantService.GrantedGuest(order, _contextAccessor.WorkContext.CurrentCustomer, storeId) == null)
            return false;

        return order.OrderItems.SelectMany(x => x.Attributes).Concat(order.CheckoutAttributes)
            .Any(x => Guid.TryParse(x.Value, out var guid) && guid == downloadGuid);
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetDownload(Guid orderItemId, bool agree = false)
    {
        var orderItem = await _orderService.GetOrderItemByGuid(orderItemId);
        if (orderItem == null)
            return NotFound();

        var order = await _orderService.GetOrderByOrderItemId(orderItem.Id);
        var product = await _productService.GetProductById(orderItem.ProductId);
        if (!order.IsDownloadAllowed(orderItem, product))
            return Content("Downloads are not allowed");

        if (_customerSettings.DownloadableProductsValidateUser)
        {
            if (_contextAccessor.WorkContext.CurrentCustomer == null)
                return Challenge();

            if (!await OrderAccess(order))
                return Content("This is not your order");
        }

        var download = await _downloadService.GetDownloadById(product.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (product.HasUserAgreement)
            if (!agree)
                return RedirectToRoute("DownloadUserAgreement", new { orderItemId });


        if (!product.UnlimitedDownloads && orderItem.DownloadCount >= product.MaxNumberOfDownloads)
            return ReachedMaximumNumberOfDownloads(product);


        if (download.UseDownloadUrl)
        {
            //a download that delivers nothing does not use up an allowed download
            if (string.IsNullOrEmpty(download.DownloadUrl))
                return Content("Download data is not available any more.");

            if (!await _orderService.CountDownload(orderItem.Id, MaxNumberOfDownloads(product)))
                return ReachedMaximumNumberOfDownloads(product);

            //return result
            return new RedirectResult(download.DownloadUrl);
        }

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        if (product.ProductTypeId != ProductType.BundledProduct)
        {
            if (!await _orderService.CountDownload(orderItem.Id, MaxNumberOfDownloads(product)))
                return ReachedMaximumNumberOfDownloads(product);

            var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : product.Id;
            var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
                ? download.ContentType
                : "application/octet-stream";
            return new FileContentResult(download.DownloadBinary, contentType)
                { FileDownloadName = fileName + download.Extension };
        }

        //the archive is built before the download is counted, so a download that fails does not use one up
        var archive = await GetBundleArchive(product, download, download.DownloadBinary);
        if (!await _orderService.CountDownload(orderItem.Id, MaxNumberOfDownloads(product)))
        {
            await archive.DisposeAsync();
            return ReachedMaximumNumberOfDownloads(product);
        }

        //the response disposes the archive once it is sent
        return File(archive, "application/zip",
            $"{Regex.Replace(product.Name, "[^A-Za-z0-9 _]", "", RegexOptions.Compiled, TimeSpan.FromSeconds(1))}.zip");
    }

    private static int? MaxNumberOfDownloads(Product product)
    {
        return product.UnlimitedDownloads ? null : product.MaxNumberOfDownloads;
    }

    private ContentResult ReachedMaximumNumberOfDownloads(Product product)
    {
        return Content(string.Format(_translationService.GetResource("DownloadableProducts.ReachedMaximumNumber"),
            product.MaxNumberOfDownloads));
    }

    /// <summary>
    ///     Zips the binary downloads of a bundled product and of its downloadable components in memory
    /// </summary>
    /// <returns>The archive, positioned at its start</returns>
    private async Task<MemoryStream> GetBundleArchive(Product product, Download download, byte[] binary)
    {
        var files = new List<(string Name, byte[] Binary)> { (ArchiveEntryName(download, product.Id), binary) };
        foreach (var bundle in product.BundleProducts)
        {
            var p1 = await _productService.GetProductById(bundle.ProductId);
            if (p1 is not { IsDownload: true }) continue;

            var d1 = await _downloadService.GetDownloadById(p1.DownloadId);
            if (d1 is not { UseDownloadUrl: false, DownloadBinary: { } d1Binary }) continue;
            files.Add((ArchiveEntryName(d1, p1.Id), d1Binary));
        }

        //sized up front for the files, which the fastest compression barely grows when they are already compressed,
        //so the buffer is not copied while the archive is written
        var size = files.Sum(x => (long)x.Binary.Length);
        var memoryStream = new MemoryStream((int)Math.Min(size + size / 100 + 1024L * files.Count, Array.MaxLength));
        try
        {
            using (var zipArchive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
            {
                var entryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (name, fileBinary) in files)
                    await AddArchiveEntry(zipArchive, entryNames, name, fileBinary);
            }

            memoryStream.Position = 0;
            return memoryStream;
        }
        catch
        {
            await memoryStream.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    ///     The name of a download in the archive: the file name alone, so no entry points outside the folder it is
    ///     extracted to
    /// </summary>
    private static string ArchiveEntryName(Download download, string fallbackName)
    {
        var fileName = (!string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : fallbackName) +
                       download.Extension;
        fileName = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        return !string.IsNullOrWhiteSpace(fileName.Trim('.')) ? fileName : fallbackName;
    }

    /// <summary>
    ///     Adds a file to the archive, numbering its name when another entry already has it
    /// </summary>
    private static async Task AddArchiveEntry(ZipArchive zipArchive, HashSet<string> entryNames, string fileName,
        byte[] binary)
    {
        var entryName = fileName;
        for (var i = 2; !entryNames.Add(entryName); i++)
            entryName = $"{Path.GetFileNameWithoutExtension(fileName)} ({i}){Path.GetExtension(fileName)}";

        await using var entryStream = zipArchive.CreateEntry(entryName, CompressionLevel.Fastest).Open();
        await entryStream.WriteAsync(binary);
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetLicense(Guid orderItemId)
    {
        var orderItem = await _orderService.GetOrderItemByGuid(orderItemId);
        if (orderItem == null)
            return NotFound();

        var order = await _orderService.GetOrderByOrderItemId(orderItem.Id);
        var product = await _productService.GetProductById(orderItem.ProductId);
        if (!order.IsLicenseDownloadAllowed(orderItem, product))
            return Content("Downloads are not allowed");

        if (_customerSettings.DownloadableProductsValidateUser)
            if (!await OrderAccess(order))
                return Challenge();

        var download = await _downloadService.GetDownloadById(!string.IsNullOrEmpty(orderItem.LicenseDownloadId)
            ? orderItem.LicenseDownloadId
            : "");
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : product.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetFileUpload(Guid downloadId)
    {
        var download = await _downloadService.GetDownloadByGuid(downloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (_contextAccessor.WorkContext.CurrentCustomer == null ||
            (!await _groupService.IsAdmin(_contextAccessor.WorkContext.CurrentCustomer)
             && download.CustomerId != _contextAccessor.WorkContext.CurrentCustomer.Id
             && !await GrantedOrderUpload(downloadId)))
            return Challenge();

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : downloadId.ToString();
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetOrderNoteFile(string orderNoteId)
    {
        var orderNote = await _orderService.GetOrderNote(orderNoteId);
        if (orderNote == null)
            return NotFound();

        var order = await _orderService.GetOrderById(orderNote.OrderId);
        if (order == null)
            return NotFound();

        if (!await OrderAccess(order))
            return Challenge();

        //the order's page shows the notes meant for the customer only; the staff open the others in the panels
        if (!orderNote.DisplayToCustomer)
            return NotFound();

        var download = await _downloadService.GetDownloadById(orderNote.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : orderNote.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetShipmentNoteFile(string shipmentNoteId,
        [FromServices] IShipmentService shipmentService)
    {
        var shipmentNote = await shipmentService.GetShipmentNote(shipmentNoteId);
        if (shipmentNote == null)
            return NotFound();

        var shipment = await shipmentService.GetShipmentById(shipmentNote.ShipmentId);
        if (shipment == null)
            return NotFound();

        var order = await _orderService.GetOrderById(shipment.OrderId);
        if (order == null)
            return NotFound();

        if (!await OrderAccess(order))
            return Challenge();

        //the shipment's page shows the notes meant for the customer only; the staff open the others in the panels
        if (!shipmentNote.DisplayToCustomer)
            return NotFound();

        var download = await _downloadService.GetDownloadById(shipmentNote.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : shipmentNote.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetCustomerNoteFile(string customerNoteId,
        [FromServices] ICustomerNoteService customerNoteService)
    {
        if (string.IsNullOrEmpty(customerNoteId))
            return Content("Download is not available.");

        var customerNote = await customerNoteService.GetCustomerNote(customerNoteId);
        if (customerNote == null)
            return NotFound();

        if (_contextAccessor.WorkContext.CurrentCustomer == null || customerNote.CustomerId != _contextAccessor.WorkContext.CurrentCustomer.Id)
            return Challenge();

        //the account's notes page shows the notes meant for the customer only
        if (!customerNote.DisplayToCustomer)
            return NotFound();

        var download = await _downloadService.GetDownloadById(customerNote.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : customerNote.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetMerchandiseReturnNoteFile(string merchandiseReturnNoteId)
    {
        var merchandiseReturnNote = await _merchandiseReturnService.GetMerchandiseReturnNote(merchandiseReturnNoteId);
        if (merchandiseReturnNote == null)
            return NotFound();

        var merchandiseReturn =
            await _merchandiseReturnService.GetMerchandiseReturnById(merchandiseReturnNote.MerchandiseReturnId);
        if (merchandiseReturn == null)
            return NotFound();

        //whoever may see the return on its page: the customer, the account that owns theirs, or the guest of the
        //order who holds its grant
        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        var order = await _orderService.GetOrderById(merchandiseReturn.OrderId);
        if ((customer == null || !await merchandiseReturn.Access(customer, _groupService)) &&
            (!_guestOrderGrantService.ReturnsAllowed ||
             await _guestOrderGrantService.GrantedGuest(order, customer,
                 _contextAccessor.StoreContext.CurrentStore.Id) == null))
            return Challenge();

        //in the store of its order, and only a note the customer is shown
        if (order == null || order.StoreId != _contextAccessor.StoreContext.CurrentStore.Id ||
            !merchandiseReturnNote.DisplayToCustomer)
            return NotFound();

        var download = await _downloadService.GetDownloadById(merchandiseReturnNote.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : merchandiseReturnNote.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetDocumentFile(string documentId,
        [FromServices] IDocumentService documentService,
        [FromServices] IAclService aclService)
    {
        if (string.IsNullOrEmpty(documentId))
            return Content("Download is not available.");

        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        if (customer == null || !await _groupService.IsRegistered(customer))
            return Challenge();

        //a document of another customer answers the same as a missing one
        var document = await documentService.GetById(documentId);
        if (document is not { Published: true } || document.CustomerId != customer.Id)
            return NotFound();

        //ACL (access control list) and store access
        if (!aclService.Authorize(document, customer) ||
            !aclService.Authorize(document, _contextAccessor.StoreContext.CurrentStore.Id))
            return NotFound();

        var download = await _downloadService.GetDownloadById(document.DownloadId);
        if (download == null)
            return Content("Download is not available any more.");

        if (download.UseDownloadUrl)
            return RedirectToDownloadUrl(download);

        //binary download
        if (download.DownloadBinary == null)
            return Content("Download data is not available any more.");

        //return result
        var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : document.Id;
        var contentType = !string.IsNullOrWhiteSpace(download.ContentType)
            ? download.ContentType
            : "application/octet-stream";
        return new FileContentResult(download.DownloadBinary, contentType)
            { FileDownloadName = fileName + download.Extension };
    }

    private IActionResult RedirectToDownloadUrl(Download download)
    {
        return string.IsNullOrEmpty(download.DownloadUrl)
            ? Content("Download data is not available any more.")
            : new RedirectResult(download.DownloadUrl);
    }
}
