using Grand.Business.Core.Events.Catalog;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Permissions;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Infrastructure;
using Grand.Web.Commands.Models.Products;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Extensions;
using Grand.Web.Common.Filters;
using Grand.Web.Common.RequestCustomerResolvers;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Common.Startup;
using Grand.Web.Events;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Catalog;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Grand.Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using System.Globalization;
using Grand.SharedKernel.Attributes;
using Grand.SharedKernel.Extensions;
using Grand.Web.Common.Localization;

namespace Grand.Web.Controllers;

[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class ProductController : BasePublicController
{
    #region Constructors

    public ProductController(
        IProductService productService,
        IContextAccessor contextAccessor,
        IRequestTranslationService translationService,
        IRecentlyViewedProductsService recentlyViewedProductsService,
        IAclService aclService,
        IPermissionService permissionService,
        IMediator mediator,
        CatalogSettings catalogSettings,
        CaptchaSettings captchaSettings,
        IGuestCustomerPersistence guestCustomerPersistence,
        ILogger<ProductController> logger
    )
    {
        _productService = productService;
        _contextAccessor = contextAccessor;
        _translationService = translationService;
        _recentlyViewedProductsService = recentlyViewedProductsService;
        _aclService = aclService;
        _permissionService = permissionService;
        _mediator = mediator;
        _catalogSettings = catalogSettings;
        _captchaSettings = captchaSettings;
        _guestCustomerPersistence = guestCustomerPersistence;
        _logger = logger;
    }

    #endregion

    #region Recently viewed products

    [HttpGet]
    public virtual async Task<IActionResult> RecentlyViewedProducts()
    {
        if (!_catalogSettings.RecentlyViewedProductsEnabled)
            return Content("");

        var products = await _recentlyViewedProductsService.GetRecentlyViewedProducts(_contextAccessor.WorkContext.CurrentCustomer,
            _contextAccessor.StoreContext.CurrentStore.Id,
            _catalogSettings.RecentlyViewedProductsNumber);

        //prepare model
        var model = await _mediator.Send(new GetProductOverview {
            Products = products
        });

        return View(model);
    }

    #endregion

    #region Related products

    [HttpGet]
    public virtual async Task<IActionResult> RelatedProducts(string productId, int? productThumbPictureSize)
    {
        //a product deleted meanwhile has none
        var productIds = ((await _productService.GetProductById(productId))?.RelatedProducts ?? []).OrderBy(x => x.DisplayOrder)
            .Select(x => x.ProductId2).OfType<string>().ToArray();

        //load products
        var products = await _productService.GetProductsByIds(productIds, _contextAccessor.CatalogAccess());

        var model = await _mediator.Send(new GetProductOverview {
            PreparePictureModel = true,
            PreparePriceModel = true,
            PrepareSpecificationAttributes = _catalogSettings.ShowSpecAttributeOnCatalogPages,
            ProductThumbPictureSize = productThumbPictureSize,
            Products = products
        });

        return View(model);
    }

    #endregion


    #region Recently added products

    [HttpGet]
    public virtual async Task<IActionResult> NewProducts()
    {
        if (!_catalogSettings.NewProductsEnabled)
            return Content("");

        var products = (await _productService.SearchProducts(
            access: _contextAccessor.CatalogAccess(),
            visibleIndividuallyOnly: true,
            markedAsNewOnly: true,
            orderBy: ProductSortingEnum.CreatedOn,
            pageSize: _catalogSettings.NewProductsNumber)).products;


        //prepare model
        var model = await _mediator.Send(new GetProductOverview {
            PrepareSpecificationAttributes = _catalogSettings.ShowSpecAttributeOnCatalogPages,
            Products = products
        });

        return View(model);
    }

    #endregion

    #region Email a friend

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    [DenySystemAccount]
    public virtual async Task<IActionResult> ProductEmailAFriend(ProductEmailAFriendModel model)
    {
        var product = await _productService.GetProductById(model.ProductId);
        if (product is not { Published: true } || !_catalogSettings.EmailAFriendEnabled)
            return Content("");

        if (ModelState.IsValid)
        {
            await _mediator.Send(new SendProductEmailAFriendMessageCommand {
                Host = _contextAccessor.StoreContext.CurrentHost,
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                Product = product,
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Model = model
            });

            model.ProductId = product.Id;
            model.ProductName = product.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id);
            model.ProductSeName = product.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id);

            model.SuccessfullySent = true;
            model.Result = _translationService.GetResource("Products.EmailAFriend.SuccessfullySent");

            return Json(model);
        }

        //If we got this far, something failed, redisplay form
        model.ProductId = product.Id;
        model.ProductName = product.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.ProductSeName = product.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id);
        model.DisplayCaptcha = _captchaSettings.Enabled && _captchaSettings.ShowOnEmailProductToFriendPage;
        model.SuccessfullySent = false;
        model.Result = string.Join(",", ModelState.Values.SelectMany(v => v.Errors).Select(x => x.ErrorMessage));

        return Json(model);
    }

    #endregion

    #region Ask question

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    [DenySystemAccount]
    public virtual async Task<IActionResult> AskQuestionOnProduct(ProductAskQuestionSimpleModel model)
    {
        var product = await _productService.GetProductById(model.Id);
        if (product is not { Published: true } || !_catalogSettings.AskQuestionOnProduct)
            return Json(new {
                success = false,
                message = "Product not found"
            });

        if (!ModelState.IsValid)

            return Json(new {
                success = false,
                message = string.Join(",", ModelState.Values.SelectMany(v => v.Errors).Select(x => x.ErrorMessage))
            });

        var productaskqestionmodel = new ProductAskQuestionModel {
            Email = model.AskQuestionEmail,
            FullName = model.AskQuestionFullName,
            Phone = model.AskQuestionPhone,
            Message = model.AskQuestionMessage
        };

        // email
        await _mediator.Send(new SendProductAskQuestionMessageCommand {
            Host = _contextAccessor.StoreContext.CurrentHost,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = productaskqestionmodel,
            Product = product,
            RemoteIpAddress = HttpContext.Connection?.RemoteIpAddress?.ToString()
        });

        //return Json
        return Json(new {
            success = true,
            message = _translationService.GetResource("Products.AskQuestion.SuccessfullySent")
        });
    }

    #endregion

    #region Calendar

    [HttpPost]
    public virtual async Task<IActionResult> GetDatesForMonth(string productId, int month, string? parameter, int year,
        [FromServices] IProductReservationService productReservationService)
    {
        var product = await _productService.GetProductById(productId);
        if (product == null || !await CanViewOnStorefront(product))
            return Json(Array.Empty<object>());

        if (month is < 1 or > 12 || year is < 1 or > 9998)
            return Json(Array.Empty<object>());
        //the month of the store's calendar
        var storeTimeZone = await productReservationService.GetTimeZone(product);
        var storeMonth = new DateTime(year, month, 1);
        var monthStart = storeMonth.StoreTimeToUtc(storeTimeZone);
        var to = storeMonth.AddMonths(1).StoreTimeToUtc(storeTimeZone);
        //a day product may be booked for the store's today, whose slot began at the store's midnight
        var firstBookable = product.FirstBookableSlot(DateTime.UtcNow, storeTimeZone);
        if (to <= firstBookable)
            return Json(Array.Empty<object>());
        var from = monthStart > firstBookable ? monthStart : firstBookable;

        //a slot in another customer's cart is not offered; of the customer's own, the hour slots of the cart are
        //left out as before, and a day range stays, so an item edited in the cart can keep or extend its dates
        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        var inCart = customer.ShoppingCartItems.Where(x => !string.IsNullOrEmpty(x.ReservationId))
            .Select(x => x.ReservationId).ToHashSet();
        var reservations = (await productReservationService.GetProductReservationsByProductId(productId, true, from,
                to, parameter: parameter, availableToCustomerId: customer.Id))
            .Where(x => !inCart.Contains(x.Id));

        //the calendar script reads only these two fields, and the day and the hour of the store's time as written
        var toReturn = reservations.GroupBy(x => x.Date)
            .Select(x => new { x.First().Id, Date = x.Key.ToStoreTime(storeTimeZone) }).ToList();

        return Json(toReturn);
    }

    /// <summary>
    ///     What the customer can book of a reservation product between two store dates (yyyy-MM-dd, both included): by
    ///     days, a year at most, each date a range starts on with the last end date it can take on one resource; by
    ///     minutes or hours, a month at most, each date with its free slots. A cart item edited keeps its own slots.
    /// </summary>
    [HttpGet]
    public virtual async Task<IActionResult> ReservationAvailability(string productId, DateTime from, DateTime to,
        string? parameter, string? shoppingCartItemId,
        [FromServices] IProductReservationService productReservationService)
    {
        var product = await _productService.GetProductById(productId);
        if (product is not { ProductTypeId: ProductType.Reservation } || !await CanViewOnStorefront(product))
            return Json(Array.Empty<object>());

        //the slots of a month by minutes or hours are already many to read at once
        var maxDates = product.IntervalUnitId == IntervalUnit.Day ? 366 : 31;
        if (to.Year > 9998 || to < from || (to - from).TotalDays >= maxDates)
            return Json(Array.Empty<object>());

        var dates = await productReservationService.GetAvailability(product,
            _contextAccessor.WorkContext.CurrentCustomer, from, to, parameter, shoppingCartItemId);

        //store dates and times as written, whatever the time zone of the browser
        if (product.IntervalUnitId == IntervalUnit.Day)
            return Json(dates.Select(x => new {
                Date = x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                LastEndDate = x.LastEndDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            }));

        return Json(dates.Select(x => new {
            Date = x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Slots = x.Slots.Select(s => new {
                s.Id, Time = s.Time.ToString("HH:mm", CultureInfo.InvariantCulture), s.Parameter, s.Duration
            })
        }));
    }

    #endregion

    #region Fields

    private readonly IProductService _productService;
    private readonly IContextAccessor _contextAccessor;
    private readonly IRequestTranslationService _translationService;
    private readonly IRecentlyViewedProductsService _recentlyViewedProductsService;
    private readonly IAclService _aclService;
    private readonly IPermissionService _permissionService;
    private readonly IMediator _mediator;
    private readonly CatalogSettings _catalogSettings;
    private readonly CaptchaSettings _captchaSettings;
    private readonly IGuestCustomerPersistence _guestCustomerPersistence;
    private readonly ILogger<ProductController> _logger;

    #endregion

    #region Utilities

    //whether the current customer may see the product on the storefront: the product page, its quick view and its
    //reservation calendar. A catalog manager may preview a product that is unpublished or outside its availability window.
    private async Task<bool> CanViewOnStorefront(Product product)
    {
        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        //published?
        if (!product.Published && !_catalogSettings.AllowViewUnpublishedProductPage &&
            !await _permissionService.Authorize(StandardPermission.ManageProducts, customer))
            return false;

        //ACL (access control list) and store access
        if (!_aclService.Authorize(product, customer) ||
            !_aclService.Authorize(product, _contextAccessor.StoreContext.CurrentStore.Id))
            return false;

        //availability dates
        return product.IsAvailable() || product.ProductTypeId == ProductType.Auction ||
               await _permissionService.Authorize(StandardPermission.ManageProducts, customer);
    }

    //the view counter is statistics only - a failed write must not fail the page
    private async Task CountProductView(Product product)
    {
        try
        {
            await _productService.IncrementProductField(product, x => x.Viewed, 1);
        }
        catch (Exception exc)
        {
            _logger.LogWarning(exc, "Could not count the view of product {ProductId}", product.Id);
        }
    }

    #endregion

    #region Product details page

    [HttpGet]
    public virtual async Task<ActionResult<ProductDetailsModel>> ProductDetails(string productId)
    {
        var product = await _productService.GetProductById(productId);
        if (product == null)
            return NotFound();

        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        if (!await CanViewOnStorefront(product))
            return NotFound();

        //visible individually?
        if (!product.VisibleIndividually)
        {
            //is this one an associated products?
            var parentGroupedProduct = await _productService.GetProductById(product.ParentGroupedProductId);
            return parentGroupedProduct == null
                ? RedirectToRoute("HomePage")
                : RedirectToRoute("Product",
                    new { SeName = parentGroupedProduct.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id) });
        }

        //prepare the model
        var model = await _mediator.Send(new GetProductDetailsPage {
            Store = _contextAccessor.StoreContext.CurrentStore,
            Product = product,
            IsAssociatedProduct = false
        });

        //product layout
        var productLayoutViewPath = await _mediator.Send(new GetProductLayoutViewPath
            { ProductLayoutId = product.ProductLayoutId });

        //save as recently viewed - not for the guest that is not saved yet: its rows would stay orphaned
        if (!_guestCustomerPersistence.IsTransient(customer.Id))
            await _recentlyViewedProductsService.AddProductToRecentlyViewedList(customer.Id, product.Id);

        //display "edit" (manage) link
        if (await _permissionService.Authorize(StandardPermission.ManageAccessAdminPanel, customer) &&
            await _permissionService.Authorize(StandardPermission.ManageProducts, customer))
            //a vendor should have access only to his products
            if (_contextAccessor.WorkContext.CurrentVendor == null || _contextAccessor.WorkContext.CurrentVendor.Id == product.VendorId)
                DisplayEditLink(Url.Action("Edit", "Product", new { id = product.Id, area = "Admin" }));
        await CountProductView(product);

        return View(productLayoutViewPath, model);
    }

    //handle product attribute selection event. this way we return new price, overridden gtin/sku/mpn
    //currently we use this method on the product details pages
    [HttpPost]
    public virtual async Task<ActionResult<ProductDetailsModel>> ProductDetails_AttributeChange(ProductModel model)
    {
        var product = await _productService.GetProductById(model.ProductId);
        if (product == null)
            return new JsonResult("");

        var modelProduct = await _mediator.Send(new GetProductDetailsAttributeChange {
            Currency = _contextAccessor.WorkContext.WorkingCurrency,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = model,
            Product = product
        });

        return Json(new {
            gtin = modelProduct.Gtin,
            mpn = modelProduct.Mpn,
            sku = modelProduct.Sku,
            price = modelProduct.Price,
            stockAvailability = modelProduct.StockAvailability,
            availability = modelProduct.Availability.ToSchemaOrgUrl(),
            outOfStockSubscription = modelProduct.DisplayOutOfStockSubscription,
            buttonTextOutOfStockSubscription = modelProduct.ButtonTextOutOfStockSubscription,
            enabledattributemappingids = modelProduct.EnabledAttributeMappingIds.ToArray(),
            disabledattributemappingids = modelProduct.DisabledAttributeMappingids.ToArray(),
            notAvailableAttributeMappingids = modelProduct.NotAvailableAttributeMappingids.ToArray(),
            pictureFullSizeUrl = modelProduct.PictureFullSizeUrl,
            pictureDefaultSizeUrl = modelProduct.PictureDefaultSizeUrl
        });
    }

    //handle product warehouse selection event. this way we return stock
    [HttpPost]
    public virtual async Task<IActionResult> ProductDetails_WarehouseChange(ProductModel model,
        [FromServices] IStockQuantityService stockQuantityService)
    {
        var product = await _productService.GetProductById(model.ProductId);
        if (product == null)
            return new JsonResult("");

        var stock = stockQuantityService.GetStockStatus(product, model.WarehouseId, new List<CustomAttribute>());
        return Json(new {
            stockAvailability = string.Format(_translationService.GetResource(stock.Resource), stock.Arg0),
            availability = stock.Availability.ToSchemaOrgUrl()
        });
    }

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    public virtual async Task<IActionResult> UploadFileProductAttribute(string attributeId, string productId, IFormFile file,
        [FromServices] IDownloadService downloadService)
    {
        var product = await _productService.GetProductById(productId);
        if (product == null)
            return Json(new {
                success = false,
                downloadGuid = Guid.Empty
            });
        var attribute = product.ProductAttributeMappings.FirstOrDefault(x => x.Id == attributeId);
        if (attribute is not { AttributeControlTypeId: AttributeControlType.FileUpload })
            return Json(new {
                success = false,
                downloadGuid = Guid.Empty
            });

        if (file == null)
            return Json(new {
                success = false,
                message = "No file uploaded",
                downloadGuid = Guid.Empty
            });
        var fileName = file.FileName;
        var contentType = file.ContentType;
        var fileExtension = Path.GetExtension(fileName);

        //empty configuration must not mean "any extension allowed" - fall back to the safe default allow-list
        var allowedFileExtensions = FileExtensions.GetAllowedMediaFileTypes(attribute.ValidationFileAllowedExtensions);
        if (!allowedFileExtensions.IsAllowedMediaFileType(fileExtension))
            return Json(new {
                success = false,
                message = _translationService.GetResource("ShoppingCart.ValidationFileAllowed"),
                downloadGuid = Guid.Empty
            });

        if (attribute.ValidationFileMaximumSize.HasValue)
        {
            //compare in bytes - check the size reported by the multipart headers before buffering the file into memory
            var maxFileSizeBytes = attribute.ValidationFileMaximumSize.Value * 1024L;
            if (file.Length > maxFileSizeBytes)
                //when returning JSON the mime-type must be set to text/plain
                //otherwise some browsers will pop-up a "Save As" dialog.
                return Json(new {
                    success = false,
                    message = string.Format(_translationService.GetResource("ShoppingCart.MaximumUploadedFileSize"),
                        attribute.ValidationFileMaximumSize.Value),
                    downloadGuid = Guid.Empty
                });
        }

        var fileBinary = file.GetDownloadBits();

        var download = new Download {
            DownloadGuid = Guid.NewGuid(),
            CustomerId = _contextAccessor.WorkContext.CurrentCustomer.Id,
            UseDownloadUrl = false,
            DownloadUrl = "",
            DownloadBinary = fileBinary,
            ContentType = contentType,
            Filename = Path.GetFileNameWithoutExtension(fileName),
            Extension = fileExtension,
            DownloadType = DownloadType.ProductAttribute,
            ReferenceId = attributeId
        };
        await downloadService.InsertDownload(download);

        //when returning JSON the mime-type must be set to text/plain
        //otherwise some browsers will pop-up a "Save As" dialog.
        return Json(new {
            success = true,
            message = _translationService.GetResource("ShoppingCart.FileUploaded"),
            downloadUrl = Url.Action("GetFileUpload", "Download", new { downloadId = download.DownloadGuid }),
            downloadGuid = download.DownloadGuid
        });
    }

    #region Quick view product

    [HttpGet]
    public virtual async Task<IActionResult> QuickView(string productId)
    {
        var product = await _productService.GetProductById(productId);
        if (product == null)
            return Json(new {
                success = false,
                message = "No product found with the specified ID"
            });

        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        if (!await CanViewOnStorefront(product))
            return Json(new {
                success = false,
                message = "No product found with the specified ID"
            });

        //visible individually?
        if (!product.VisibleIndividually)
        {
            //is this one an associated products?
            var parentGroupedProduct = await _productService.GetProductById(product.ParentGroupedProductId);
            if (parentGroupedProduct == null)
                return Json(new {
                    redirect = Url.RouteUrl("HomePage")
                });
            return Json(new {
                redirect = Url.RouteUrl("Product", new { SeName = product.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id) })
            });
        }

        //prepare the model
        var model = await _mediator.Send(new GetProductDetailsPage {
            Store = _contextAccessor.StoreContext.CurrentStore,
            Product = product,
            IsAssociatedProduct = false,
            UpdateCartItem = null
        });

        //product layout
        var productLayoutViewPath = await _mediator.Send(new GetProductLayoutViewPath
            { ProductLayoutId = product.ProductLayoutId });

        //save as recently viewed - not for the guest that is not saved yet: its rows would stay orphaned
        if (!_guestCustomerPersistence.IsTransient(customer.Id))
            await _recentlyViewedProductsService.AddProductToRecentlyViewedList(customer.Id, product.Id);

        await CountProductView(product);

        return Json(new {
            success = true,
            product = true,
            model,
            layoutPath = productLayoutViewPath
        });
    }

    #endregion

    #endregion

    #region Product reviews

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    [DenySystemAccount]
    public virtual async Task<IActionResult> ProductReviews(
        ProductReviewsModel model)
    {
        var product = await _productService.GetProductById(model.ProductId);
        if (product is not { Published: true } || !product.AllowCustomerReviews)
            return Content("");

        if (ModelState.IsValid)
        {
            var productReview = await _mediator.Send(new InsertProductReviewCommand {
                Host = _contextAccessor.StoreContext.CurrentHost,
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Model = model,
                Product = product
            });

            //notification
            await _mediator.Publish(new ProductReviewEvent(product, model.AddProductReview));

            //raise event
            if (productReview.IsApproved)
                await _mediator.Publish(new ProductReviewApprovedEvent(productReview));

            model = await _mediator.Send(new GetProductReviews {
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Product = product,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Size = _catalogSettings.NumberOfReview
            });

            model.AddProductReview.Title = null;
            model.AddProductReview.ReviewText = null;

            model.AddProductReview.SuccessfullyAdded = true;
            if (!productReview.IsApproved)
            {
                model.AddProductReview.Result = _translationService.GetResource("Reviews.SeeAfterApproving");
            }
            else
            {
                model.AddProductReview.Result = _translationService.GetResource("Reviews.SuccessfullyAdded");
                model.ProductReviewOverviewModel = await _mediator.Send(new GetProductReviewOverview {
                    Product = product,
                    Language = _contextAccessor.WorkContext.WorkingLanguage,
                    Store = _contextAccessor.StoreContext.CurrentStore
                });
            }

            return Json(model);
        }

        //If we got this far, something failed, redisplay form
        var newmodel = await _mediator.Send(new GetProductReviews {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Product = product,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Size = _catalogSettings.NumberOfReview
        });

        newmodel.AddProductReview.Rating = model.AddProductReview.Rating;
        newmodel.AddProductReview.ReviewText = model.AddProductReview.ReviewText;
        newmodel.AddProductReview.Title = model.AddProductReview.Title;
        newmodel.AddProductReview.Result = string.Join(",",
            ModelState.Values.SelectMany(m => m.Errors).Select(e => e.ErrorMessage).ToList());

        return Json(newmodel);
    }

    [HttpPost]
    [DenySystemAccount]
    public virtual async Task<IActionResult> SetProductReviewHelpfulness(string productReviewId, string productId,
        bool washelpful,
        [FromServices] ICustomerService customerService,
        [FromServices] IGroupService groupService,
        [FromServices] IProductReviewService productReviewService)
    {
        //the review may have been deleted while the page was open
        var productReview = await productReviewService.GetProductReviewById(productReviewId);
        if (productReview == null)
            return NotFound();

        if (await groupService.IsGuest(_contextAccessor.WorkContext.CurrentCustomer) &&
            !_catalogSettings.AllowAnonymousUsersToReviewProduct)
            return Json(new {
                Result = _translationService.GetResource("Reviews.Helpfulness.OnlyRegistered"),
                TotalYes = productReview.HelpfulYesTotal,
                TotalNo = productReview.HelpfulNoTotal
            });

        //customers aren't allowed to vote for their own reviews
        if (productReview.CustomerId == _contextAccessor.WorkContext.CurrentCustomer.Id)
            return Json(new {
                Result = _translationService.GetResource("Reviews.Helpfulness.YourOwnReview"),
                TotalYes = productReview.HelpfulYesTotal,
                TotalNo = productReview.HelpfulNoTotal
            });

        //delete previous helpfulness
        var prh = productReview.ProductReviewHelpfulnessEntries
            .FirstOrDefault(x => x.CustomerId == _contextAccessor.WorkContext.CurrentCustomer.Id);
        if (prh != null)
        {
            //existing one
            prh.WasHelpful = washelpful;
        }
        else
        {
            //insert new helpfulness
            prh = new ProductReviewHelpfulness {
                ProductReviewId = productReview.Id,
                CustomerId = _contextAccessor.WorkContext.CurrentCustomer.Id,
                WasHelpful = washelpful
            };
            productReview.ProductReviewHelpfulnessEntries.Add(prh);
            await productReviewService.UpdateProductReview(productReview);
            if (!_contextAccessor.WorkContext.CurrentCustomer.HasContributions)
                await customerService.UpdateContributions(_contextAccessor.WorkContext.CurrentCustomer);
        }

        //new totals
        productReview.HelpfulYesTotal = productReview.ProductReviewHelpfulnessEntries.Count(x => x.WasHelpful);
        productReview.HelpfulNoTotal = productReview.ProductReviewHelpfulnessEntries.Count(x => !x.WasHelpful);
        await productReviewService.UpdateProductReview(productReview);

        return Json(new {
            Result = _translationService.GetResource("Reviews.Helpfulness.SuccessfullyVoted"),
            TotalYes = productReview.HelpfulYesTotal,
            TotalNo = productReview.HelpfulNoTotal
        });
    }

    #endregion

    #region Comparing products

    [HttpGet]
    public virtual async Task<IActionResult> SidebarCompareProducts([FromServices] MediaSettings mediaSettings)
    {
        if (!_catalogSettings.CompareProductsEnabled)
            return Content("");

        var model = await _mediator.Send(new GetCompareProducts
            { PictureProductThumbSize = mediaSettings.MiniCartThumbPictureSize });
        return Json(model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> CompareProducts([FromServices] MediaSettings mediaSettings)
    {
        if (!_catalogSettings.CompareProductsEnabled)
            return RedirectToRoute("HomePage");

        var model = await _mediator.Send(new GetCompareProducts
            { PictureProductThumbSize = mediaSettings.CartThumbPictureSize });

        return View(model);
    }

    #endregion
}