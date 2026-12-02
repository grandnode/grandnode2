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
    private readonly CustomerSettings _customerSettings;
    private readonly IMediator _mediator;

    public ReservationController(IContextAccessor contextAccessor, IMediator mediator,
        CustomerSettings customerSettings)
    {
        _contextAccessor = contextAccessor;
        _mediator = mediator;
        _customerSettings = customerSettings;
    }

    //My account / Reservations
    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> List(OrderPagingModel command)
    {
        if (_customerSettings.HideReservationsTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetCustomerReservations {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Command = command
        });
        return View(model);
    }
}
