using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Module.Api.Commands.Models.Customers;
using Grand.Module.Api.Controllers;
using Grand.Module.Api.DTOs.Customers;
using Grand.Module.Api.Queries.Models.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Controllers;

[TestClass]
public class PatchValidationTests
{
    private Mock<IMediator> _mediator;
    private CustomerGroupController _controller;

    public PatchValidationTests()
    {
        _mediator = new Mock<IMediator>();
        _mediator.Setup(m => m.Send(It.IsAny<GetGenericQuery<CustomerGroupDto, CustomerGroup>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new CustomerGroupDto { Id = "cg-2", Name = "VIP" } }.AsQueryable());

        var customer = new Customer { Id = "staff" };
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(p => p.AuthorizeAction(PermissionSystemName.Customers, PermissionActionName.Edit,
            customer)).ReturnsAsync(true);
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer);

        //the validator of the patched DTO: a name is required, like in the real CustomerGroupValidator
        var validator = new InlineValidator<CustomerGroupDto>();
        validator.RuleFor(x => x.Name).NotEmpty();
        var services = new ServiceCollection()
            .AddSingleton(contextAccessor.Object)
            .AddSingleton<IValidator<CustomerGroupDto>>(validator)
            .BuildServiceProvider();

        _controller = new CustomerGroupController(_mediator.Object, permissionService.Object) {
            ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
    }

    [TestMethod]
    public async Task Patch_ResultFailsTheValidator_BadRequestWithoutUpdating()
    {
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Name, "");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        _mediator.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Patch_ResultPassesTheValidator_Updates()
    {
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Name, "VIP Customers");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType<OkResult>(result);
        _mediator.Verify(m => m.Send(It.Is<UpdateCustomerGroupCommand>(c => c.Model.Name == "VIP Customers"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Patch_ChangesTheKey_BadRequestWithoutUpdating()
    {
        //the patch must not move the update onto another record, such as a system group
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Id, "cg-admins");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        _mediator.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
