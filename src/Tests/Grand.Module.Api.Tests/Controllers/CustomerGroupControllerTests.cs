using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Customers;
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
public class CustomerGroupControllerTests
{
    private Mock<IMediator> _mediatorMock;
    private CustomerGroupController _controller;

    [TestInitialize]
    public void Init()
    {
        _mediatorMock = new Mock<IMediator>();
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(p => p.Authorize(It.IsAny<string>())).ReturnsAsync(true);

        //the validator of the patched DTO: a name is required, like in the real CustomerGroupValidator
        var validator = new InlineValidator<CustomerGroupDto>();
        validator.RuleFor(x => x.Name).NotEmpty();
        var services = new ServiceCollection()
            .AddSingleton<IValidator<CustomerGroupDto>>(validator)
            .BuildServiceProvider();

        _controller = new CustomerGroupController(_mediatorMock.Object, permissionService.Object) {
            ControllerContext = new ControllerContext
                { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
    }

    private void SetupStoredGroup(CustomerGroupDto group)
    {
        _mediatorMock.Setup(m => m.Send(It.IsAny<GetGenericQuery<CustomerGroupDto, CustomerGroup>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((group is null ? [] : new[] { group }).AsQueryable());
    }

    [TestMethod]
    public async Task Put_StoredSystemGroup_ReturnsBadRequestWithoutUpdating()
    {
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-1", Name = "Administrators", IsSystem = true });

        var result = await _controller.Put(new CustomerGroupDto { Id = "cg-1", Name = "Renamed", IsSystem = false });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Put_StoredGroupIsNotSystem_Updates()
    {
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-2", Name = "VIP" });

        var result = await _controller.Put(new CustomerGroupDto { Id = "cg-2", Name = "VIP Customers" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _mediatorMock.Verify(m => m.Send(It.Is<UpdateCustomerGroupCommand>(c => c.Model.Id == "cg-2"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Put_UnknownGroup_ReturnsNotFound()
    {
        SetupStoredGroup(null);

        var result = await _controller.Put(new CustomerGroupDto { Id = "cg-missing", Name = "VIP" });

        Assert.IsInstanceOfType(result, typeof(NotFoundResult));
    }

    [TestMethod]
    public async Task Put_WithoutId_ReturnsBadRequest()
    {
        var result = await _controller.Put(new CustomerGroupDto { Name = "VIP" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Patch_StoredSystemGroup_ReturnsBadRequestWithoutUpdating()
    {
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-1", Name = "Administrators", IsSystem = true });
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.IsSystem, false);

        var result = await _controller.Patch("cg-1", patch);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Patch_ResultFailsTheValidator_ReturnsBadRequestWithoutUpdating()
    {
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-2", Name = "VIP" });
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Name, "");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Patch_ChangesTheKey_ReturnsBadRequestWithoutUpdating()
    {
        //the patch must not move the update onto another record, such as a system group
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-2", Name = "VIP" });
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Id, "cg-admins");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateCustomerGroupCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Patch_ResultPassesTheValidator_Updates()
    {
        SetupStoredGroup(new CustomerGroupDto { Id = "cg-2", Name = "VIP" });
        var patch = new JsonPatchDocument<CustomerGroupDto>();
        patch.Replace(x => x.Name, "VIP Customers");

        var result = await _controller.Patch("cg-2", patch);

        Assert.IsInstanceOfType(result, typeof(OkResult));
        _mediatorMock.Verify(m => m.Send(It.Is<UpdateCustomerGroupCommand>(c => c.Model.Name == "VIP Customers"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
