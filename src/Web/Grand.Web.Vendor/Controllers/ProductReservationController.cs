using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Localization;
using Grand.Web.Vendor.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.Vendor.Controllers;

[AutoValidateAntiforgeryToken]
[Area(Constants.AreaVendor)]
[AuthorizeVendor]
[AuthorizeMenu]
public class ProductReservationController(
    IProductService productService,
    IRequestTranslationService translationService,
    IProductReservationService productReservationService,
    IEnumTranslationService enumTranslationService,
    IAdminDataScope<Product> scope,
    IDateTimeService dateTimeService)
    : BaseProductReservationController(productService, translationService, productReservationService, enumTranslationService, scope,
        dateTimeService);
