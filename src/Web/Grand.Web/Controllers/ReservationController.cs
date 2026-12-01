using Grand.Business.Core.Queries.Catalog;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.SharedKernel.Attributes;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authorization;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.Controllers;

/// <summary>
///     The customer's reservations: what their orders booked, upcoming and past
/// </summary>
[DenySystemAccount]
[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class ReservationController : BasePublicController
{
    private readonly IContextAccessor _contextAccessor;
    private readonly IMediator _mediator;

    public ReservationController(IContextAccessor contextAccessor, IMediator mediator)
    {
        _contextAccessor = contextAccessor;
        _mediator = mediator;
    }

    //My account / Reservations
    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> List(OrderPagingModel command)
    {
        var store = _contextAccessor.StoreContext.CurrentStore;
        if (!await _mediator.Send(new HasReservationProductsQuery { StoreId = store.Id }))
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetCustomerReservations {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = store,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Command = command
        });
        return View(model);
    }
}
