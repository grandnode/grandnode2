using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Module.Api.Commands.Models.Customers;
using Grand.Module.Api.DTOs.Customers;
using Grand.Module.Api.Queries.Models.Customers;
using Grand.Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grand.Module.Api.Controllers;

public class CustomerController : BaseApiController
{
    private readonly ICustomerManagerService _customerManagerService;
    private readonly ICustomerService _customerService;
    private readonly IGroupService _groupService;

    private readonly CustomerSettings _customerSettings;
    private readonly IMediator _mediator;
    private readonly IPermissionService _permissionService;

    public CustomerController(
        IMediator mediator,
        IPermissionService permissionService,
        ICustomerManagerService customerManagerService,
        CustomerSettings customerSettings,
        ICustomerService customerService,
        IGroupService groupService)
    {
        _customerService = customerService;
        _groupService = groupService;
        _mediator = mediator;
        _customerManagerService = customerManagerService;
        _customerSettings = customerSettings;
        _permissionService = permissionService;
    }

    [EndpointDescription("Get entity from Customer by email")]
    [EndpointName("GetCustomerByEmail")]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CustomerDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromRoute] string email)
    {
        if (!await _permissionService.Authorize(PermissionSystemName.Customers, CurrentCustomer)) return Forbid();

        var customer = await _mediator.Send(new GetCustomerQuery { Email = email });
        if (customer == null) return NotFound();

        return Ok(customer);
    }

    [EndpointDescription("Add new entity to Customer")]
    [EndpointName("InsertCustomer")]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CustomerDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Post([FromBody] CustomerDto model)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Create, CurrentCustomer)) return Forbid();

        model = await _mediator.Send(new AddCustomerCommand { Model = model });
        return Ok(model);
    }

    [EndpointDescription("Update entity in Customer")]
    [EndpointName("UpdateCustomer")]
    [HttpPut]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CustomerDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Put([FromBody] CustomerDto model)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit, CurrentCustomer)) return Forbid();

        if (string.IsNullOrEmpty(model.Id))
            return BadRequest("Key is null or empty");

        var updated = await _mediator.Send(new UpdateCustomerCommand { Model = model });
        return updated == null ? NotFound() : Ok(updated);
    }

    [EndpointDescription("Delete entity from Customer")]
    [EndpointName("DeleteCustomer")]
    [HttpDelete("{email}")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete([FromRoute] string email)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Delete, CurrentCustomer)) return Forbid();

        var customer = await _customerService.GetCustomerByEmail(email);
        if (customer == null) return NotFound();

        //nobody deletes their own account
        if (customer.Id == CurrentCustomer.Id || await IsAdministratorOutOfReach(customer)) return Forbid();

        await _mediator.Send(new DeleteCustomerCommand { Email = email });

        return Ok();
    }

    //api/Customer/email/AddAddress
    [EndpointDescription("Invoke action AddAddress")]
    [EndpointName("AddAddress")]
    [HttpPost("{email}/AddAddress")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AddressDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddAddress([FromRoute] string email, [FromBody] AddressDto address)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit, CurrentCustomer)) return Forbid();

        var customer = await _mediator.Send(new GetCustomerQuery { Email = email });
        if (customer == null) return NotFound();

        if (await IsAdministratorOutOfReach(await _customerService.GetCustomerById(customer.Id))) return Forbid();

        address = await _mediator.Send(new AddCustomerAddressCommand { Customer = customer, Address = address });
        return Ok(address);
    }

    //api/Customer/email/UpdateAddress
    [EndpointDescription("Invoke action UpdateAddress")]
    [EndpointName("UpdateAddress")]
    [HttpPost("{email}/UpdateAddress")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AddressDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAddress([FromRoute] string email, [FromBody] AddressDto address)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit, CurrentCustomer)) return Forbid();

        var customer = await _mediator.Send(new GetCustomerQuery { Email = email });
        if (customer == null) return NotFound();

        if (await IsAdministratorOutOfReach(await _customerService.GetCustomerById(customer.Id))) return Forbid();

        var updated = await _mediator.Send(new UpdateCustomerAddressCommand { Customer = customer, Address = address });

        return Ok(updated);
    }

    //api/Customer/email/DeleteAddress
    //body: { "addressId": "xxx" }
    [EndpointDescription("Invoke action DeleteAddress")]
    [EndpointName("DeleteAddress")]
    [HttpPost("{email}/DeleteAddress")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAddress([FromRoute] string email, [FromBody] DeleteAddressDto model)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit, CurrentCustomer)) return Forbid();

        if (model == null || string.IsNullOrEmpty(model.AddressId)) return NotFound();

        var customer = await _mediator.Send(new GetCustomerQuery { Email = email });
        if (customer == null) return NotFound();

        if (await IsAdministratorOutOfReach(await _customerService.GetCustomerById(customer.Id))) return Forbid();

        var address = customer.Addresses.FirstOrDefault(x => x.Id == model.AddressId);
        if (address == null) return NotFound();

        await _mediator.Send(new DeleteCustomerAddressCommand { Customer = customer, Address = address });

        return Ok(true);
    }

    //api/Customer/email/SetPassword
    //body: { "password": "123456" }
    [EndpointDescription("Invoke action SetPassword")]
    [EndpointName("SetPassword")]
    [HttpPost("{email}/SetPassword")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetPassword([FromRoute] string email, [FromBody] PasswordDto model)
    {
        if (!await _permissionService.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit, CurrentCustomer)) return Forbid();

        if (model == null || string.IsNullOrEmpty(model.Password)) return NotFound();

        var customer = await _customerService.GetCustomerByEmail(email);
        if (customer == null) return NotFound();

        if (await IsAdministratorOutOfReach(customer)) return Forbid();

        await _customerManagerService.ChangePassword(customer, _customerSettings.DefaultPasswordFormat, model.Password);

        return Ok(true);
    }

    //only administrators manage the account of an administrator
    private async Task<bool> IsAdministratorOutOfReach(Customer? customer) =>
        customer != null && await _groupService.IsAdmin(customer) && !await _groupService.IsAdmin(CurrentCustomer);
}