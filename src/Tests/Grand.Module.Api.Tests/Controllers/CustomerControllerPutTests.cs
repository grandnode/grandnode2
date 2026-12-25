using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;
using Grand.Mediator;
using Grand.Module.Api.Commands.Models.Customers;
using Grand.Module.Api.Controllers;
using Grand.Module.Api.DTOs.Customers;
using Grand.Module.Api.Validators.Customers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Controllers;

[TestClass]
public class CustomerControllerPutTests
{
    private readonly Customer _current = new() { Id = "staff" };
    private readonly CustomerGroup _administrators = new() {
        Id = "admins", SystemName = SystemCustomerGroupNames.Administrators
    };
    private readonly Mock<ICustomerService> _customerService = new();
    private readonly Mock<IGroupService> _groupService = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly CustomerController _controller;
    private readonly ValidationFilter _filter;
    private readonly IServiceProvider _services;

    public CustomerControllerPutTests()
    {
        _mediator.Setup(m => m.Send(It.IsAny<UpdateCustomerCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UpdateCustomerCommand c, CancellationToken _) => c.Model);
        _groupService.Setup(g => g.GetCustomerGroupBySystemName(SystemCustomerGroupNames.Administrators))
            .ReturnsAsync(_administrators);

        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(x => x.AuthorizeAction(It.IsAny<string>(), It.IsAny<string>(), _current))
            .ReturnsAsync(true);

        var storeService = new Mock<IStoreService>();
        storeService.Setup(s => s.GetStoreById(It.IsAny<string>())).ReturnsAsync(new Store());
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(c => c.WorkContext.CurrentCustomer).Returns(_current);
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns<string, string, string, bool>((key, _, _, _) => key);

        _services = new ServiceCollection()
            .AddSingleton(contextAccessor.Object)
            .AddSingleton<IValidator<CustomerDto>>(new CustomerValidator(new List<IValidatorConsumer<CustomerDto>>(),
                translationService.Object, contextAccessor.Object, Mock.Of<ICountryService>(),
                _customerService.Object, storeService.Object, new CustomerSettings(), _groupService.Object))
            .BuildServiceProvider();

        _filter = new ValidationFilter(_services);
        _controller = new CustomerController(_mediator.Object, permissionService.Object,
            Mock.Of<ICustomerManagerService>(), new CustomerSettings(), _customerService.Object,
            _groupService.Object) {
            ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { RequestServices = _services } }
        };
    }

    //the request pipeline: ValidationFilter first, the action only when the filter let it through
    private async Task<IActionResult?> Put(CustomerDto model)
    {
        var httpContext = new DefaultHttpContext {
            Request = { Method = "PUT", ContentType = "application/json" }, RequestServices = _services
        };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor(),
            new ModelStateDictionary());
        var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(),
            new Dictionary<string, object?> { ["model"] = model }, _controller);

        IActionResult? result = null;
        await _filter.OnActionExecutionAsync(context, async () =>
        {
            result = await _controller.Put(model);
            return new ActionExecutedContext(context, context.Filters, _controller);
        });
        return context.Result ?? result;
    }

    private void VerifyNothingChanged() =>
        _mediator.Verify(m => m.Send(It.IsAny<UpdateCustomerCommand>(), It.IsAny<CancellationToken>()), Times.Never);

    [TestMethod]
    public async Task NonAdministrator_GrantsThemselvesTheAdministratorRole_RefusedByTheFilter()
    {
        _customerService.Setup(c => c.GetCustomerById(_current.Id)).ReturnsAsync(_current);

        var result = await Put(new CustomerDto { Id = _current.Id, Groups = [_administrators.Id] });

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        VerifyNothingChanged();
    }

    [TestMethod]
    public async Task NonAdministrator_ChangesAnAdministrator_RefusedByTheFilter()
    {
        var admin = new Customer { Id = "c1" };
        _customerService.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(admin);
        _groupService.Setup(g => g.IsAdmin(admin)).ReturnsAsync(true);

        var result = await Put(new CustomerDto { Id = "c1", Email = "new@shop.test" });

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        VerifyNothingChanged();
    }

    [TestMethod]
    public async Task EmailOfAnotherCustomer_RefusedByTheFilter()
    {
        _customerService.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(new Customer { Id = "c1" });
        _customerService.Setup(c => c.GetCustomerByEmail("taken@shop.test", It.IsAny<string>()))
            .ReturnsAsync(new Customer { Id = "c2" });

        var result = await Put(new CustomerDto { Id = "c1", Email = "taken@shop.test" });

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        VerifyNothingChanged();
    }

    [TestMethod]
    public async Task EmailLookedUpInTheCustomersStore_Updates()
    {
        //with per-store identity the store's own customer is found, not the one of another store with the e-mail
        _customerService.Setup(c => c.GetCustomerByEmail("shared@shop.test", It.IsAny<string>()))
            .ReturnsAsync(new Customer { Id = "c2" });
        _customerService.Setup(c => c.GetCustomerByEmail("shared@shop.test", "s1"))
            .ReturnsAsync(new Customer { Id = "c1" });

        var result = await Put(new CustomerDto { Id = "c1", Email = "shared@shop.test", StoreId = "s1" });

        Assert.IsInstanceOfType<OkObjectResult>(result);
    }

    [TestMethod]
    public async Task NonAdministrator_ChangesAnotherCustomer_Updates()
    {
        _customerService.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(new Customer { Id = "c1" });

        var result = await Put(new CustomerDto { Id = "c1", Groups = ["registered"], StoreId = "s1" });

        Assert.IsInstanceOfType<OkObjectResult>(result);
        _mediator.Verify(m => m.Send(It.Is<UpdateCustomerCommand>(c => c.Model.Id == "c1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task NonAdministrator_GroupsNull_Updates()
    {
        var result = await Put(new CustomerDto { Id = "c1", Groups = null!, StoreId = "s1" });

        Assert.IsInstanceOfType<OkObjectResult>(result);
    }

    [TestMethod]
    public async Task NonAdministrator_CustomerWithoutStore_RefusedByTheFilter()
    {
        var result = await Put(new CustomerDto { Id = "c1" });

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        VerifyNothingChanged();
    }

    [TestMethod]
    public async Task Administrator_CustomerWithoutStore_Updates()
    {
        _groupService.Setup(g => g.IsAdmin(_current)).ReturnsAsync(true);

        var result = await Put(new CustomerDto { Id = "c1" });

        Assert.IsInstanceOfType<OkObjectResult>(result);
    }

    [TestMethod]
    public async Task Administrator_GrantsTheAdministratorRole_Updates()
    {
        _groupService.Setup(g => g.IsAdmin(_current)).ReturnsAsync(true);

        var result = await Put(new CustomerDto { Id = "c1", Groups = [_administrators.Id] });

        Assert.IsInstanceOfType<OkObjectResult>(result);
    }
}
