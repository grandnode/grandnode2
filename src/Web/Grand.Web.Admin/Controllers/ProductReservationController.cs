using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Domain.Catalog;
using Grand.Web.Admin.Extensions;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.Admin.Controllers;

[AuthorizeAdmin]
[AutoValidateAntiforgeryToken]
[Area(Constants.AreaAdmin)]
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
