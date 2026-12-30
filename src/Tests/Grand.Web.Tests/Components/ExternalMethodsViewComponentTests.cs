using Grand.Business.Core.Interfaces.Authentication;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Web.Components;
using Grand.Web.Models.Customer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Security.Claims;

namespace Grand.Web.Tests.Components;

[TestClass]
public class ExternalMethodsViewComponentTests
{
    [TestMethod]
    public async Task InvokeAsync_SignedInCustomerWithLinkedProvider_KeepsItsButtonToReconnect()
    {
        const string systemName = "ExternalAuth.Google";
        var provider = new Mock<IExternalAuthenticationProvider>();
        provider.Setup(p => p.SystemName).Returns(systemName);
        provider.Setup(p => p.GetPublicViewComponentName()).ReturnsAsync("GoogleAuthentication");
        var external = new Mock<IExternalAuthenticationService>();
        external.Setup(x => x.LoadActiveAuthenticationProviders(It.IsAny<Customer>(), It.IsAny<Domain.Stores.Store>()))
            .Returns([provider.Object]);
        external.Setup(x => x.GetExternalIdentifiers(It.IsAny<Customer>()))
            .ReturnsAsync([new ExternalAuthentication { ProviderSystemName = systemName }]);
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.WorkContext.CurrentCustomer).Returns(new Customer { Id = "c1" });
        contextAccessor.Setup(c => c.StoreContext.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var component = new ExternalMethodsViewComponent(external.Object, contextAccessor.Object) {
            ViewComponentContext = new ViewComponentContext {
                ViewContext = new ViewContext {
                    HttpContext = new DefaultHttpContext {
                        User = new ClaimsPrincipal(new ClaimsIdentity([], "Test"))
                    }
                }
            }
        };

        var result = Assert.IsInstanceOfType<ViewViewComponentResult>(await component.InvokeAsync());

        var model = Assert.IsInstanceOfType<List<ExternalAuthenticationMethodModel>>(result.ViewData!.Model);
        Assert.AreEqual("GoogleAuthentication", model.Single().ViewComponentName);
    }
}
