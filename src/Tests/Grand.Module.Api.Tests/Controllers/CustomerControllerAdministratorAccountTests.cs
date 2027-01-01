using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Module.Api.Commands.Models.Customers;
using Grand.Module.Api.Controllers;
using Grand.Module.Api.DTOs.Customers;
using Grand.Module.Api.Queries.Models.Customers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Controllers;

[TestClass]
public class CustomerControllerAdministratorAccountTests
{
    private const string Email = "c1@shop.test";

    private readonly Customer _current = new() { Id = "staff", Email = "staff@shop.test" };
    private readonly Customer _target = new() { Id = "c1", Email = Email };
    private readonly Mock<IGroupService> _groupService = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly CustomerController _controller;

    public CustomerControllerAdministratorAccountTests()
    {
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(x => x.AuthorizeAction(It.IsAny<string>(), It.IsAny<string>(), _current))
            .ReturnsAsync(true);
        var customerService = new Mock<ICustomerService>();
        customerService.Setup(x => x.GetCustomerByEmail(_target.Email, It.IsAny<string>())).ReturnsAsync(_target);
        customerService.Setup(x => x.GetCustomerByEmail(_current.Email, It.IsAny<string>())).ReturnsAsync(_current);
        customerService.Setup(x => x.GetCustomerById(_target.Id)).ReturnsAsync(_target);
        _mediator.Setup(x => x.Send(It.IsAny<GetCustomerQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerDto { Id = _target.Id, Email = Email, Addresses = [new AddressDto { Id = "a1" }] });

        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(_current);
        var services = new ServiceCollection().AddSingleton(contextAccessor.Object).BuildServiceProvider();

        _controller = new CustomerController(_mediator.Object, permissionService.Object,
            Mock.Of<ICustomerManagerService>(), new CustomerSettings(), customerService.Object,
            _groupService.Object) {
            ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
    }

    private void TargetIsAdministrator() => _groupService.Setup(x => x.IsAdmin(_target)).ReturnsAsync(true);

    private void CurrentIsAdministrator() => _groupService.Setup(x => x.IsAdmin(_current)).ReturnsAsync(true);

    private void VerifySent<TCommand>(Times times) where TCommand : IRequest<bool> =>
        _mediator.Verify(x => x.Send(It.IsAny<TCommand>(), It.IsAny<CancellationToken>()), times);

    [TestMethod]
    public async Task NonAdministrator_DeletesAnAdministrator_Forbidden()
    {
        TargetIsAdministrator();

        var result = await _controller.Delete(Email);

        Assert.IsInstanceOfType<ForbidResult>(result);
        VerifySent<DeleteCustomerCommand>(Times.Never());
    }

    [TestMethod]
    public async Task Administrator_DeletesAnAdministrator_Deleted()
    {
        TargetIsAdministrator();
        CurrentIsAdministrator();

        var result = await _controller.Delete(Email);

        Assert.IsInstanceOfType<OkResult>(result);
        VerifySent<DeleteCustomerCommand>(Times.Once());
    }

    [TestMethod]
    public async Task NonAdministrator_DeletesACustomer_Deleted()
    {
        var result = await _controller.Delete(Email);

        Assert.IsInstanceOfType<OkResult>(result);
        VerifySent<DeleteCustomerCommand>(Times.Once());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DeletesOwnAccount_Forbidden(bool administrator)
    {
        if (administrator) CurrentIsAdministrator();

        var result = await _controller.Delete(_current.Email!);

        Assert.IsInstanceOfType<ForbidResult>(result);
        VerifySent<DeleteCustomerCommand>(Times.Never());
    }

    [TestMethod]
    public async Task Delete_UnknownEmail_NotFound()
    {
        var result = await _controller.Delete("nobody@shop.test");

        Assert.IsInstanceOfType<NotFoundResult>(result);
        VerifySent<DeleteCustomerCommand>(Times.Never());
    }

    [TestMethod]
    public async Task NonAdministrator_AddsAnAddressToAnAdministrator_Forbidden()
    {
        TargetIsAdministrator();

        var result = await _controller.AddAddress(Email, new AddressDto());

        Assert.IsInstanceOfType<ForbidResult>(result);
        _mediator.Verify(x => x.Send(It.IsAny<AddCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task NonAdministrator_UpdatesAnAdministratorsAddress_Forbidden()
    {
        TargetIsAdministrator();

        var result = await _controller.UpdateAddress(Email, new AddressDto { Id = "a1" });

        Assert.IsInstanceOfType<ForbidResult>(result);
        _mediator.Verify(x => x.Send(It.IsAny<UpdateCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task NonAdministrator_DeletesAnAdministratorsAddress_Forbidden()
    {
        TargetIsAdministrator();

        var result = await _controller.DeleteAddress(Email, new DeleteAddressDto { AddressId = "a1" });

        Assert.IsInstanceOfType<ForbidResult>(result);
        VerifySent<DeleteCustomerAddressCommand>(Times.Never());
    }

    [TestMethod]
    public async Task Administrator_ChangesAnAdministratorsAddresses_Sent()
    {
        TargetIsAdministrator();
        CurrentIsAdministrator();

        await _controller.AddAddress(Email, new AddressDto());
        await _controller.UpdateAddress(Email, new AddressDto { Id = "a1" });
        await _controller.DeleteAddress(Email, new DeleteAddressDto { AddressId = "a1" });

        _mediator.Verify(x => x.Send(It.IsAny<AddCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _mediator.Verify(x => x.Send(It.IsAny<UpdateCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifySent<DeleteCustomerAddressCommand>(Times.Once());
    }

    [TestMethod]
    public async Task NonAdministrator_ChangesACustomersAddresses_Sent()
    {
        await _controller.AddAddress(Email, new AddressDto());
        await _controller.UpdateAddress(Email, new AddressDto { Id = "a1" });
        await _controller.DeleteAddress(Email, new DeleteAddressDto { AddressId = "a1" });

        _mediator.Verify(x => x.Send(It.IsAny<AddCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _mediator.Verify(x => x.Send(It.IsAny<UpdateCustomerAddressCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifySent<DeleteCustomerAddressCommand>(Times.Once());
    }
}
