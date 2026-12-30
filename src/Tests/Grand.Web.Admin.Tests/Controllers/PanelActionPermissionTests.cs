extern alias StoreHost;
extern alias VendorHost;

using System.Reflection;
using Grand.Domain.Permissions;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class PanelActionPermissionTests
{
    // [PermissionAuthorize] only asks whether the customer may open the feature. Where the permission
    // is split into actions, every action that accepts a write request also has to name the one it needs.
    [TestMethod]
    public void WriteActions_RequireAPermissionAction()
    {
        var splitPermissions = typeof(StandardPermission)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.GetValue(null))
            .OfType<Permission>()
            .Where(permission => permission.Actions.Count > 0)
            .Select(permission => permission.SystemName)
            .ToHashSet();

        // concrete controllers of each panel, so inherited and overridden actions are checked as MVC sees them
        var actions = new[] {
                typeof(Grand.Web.Admin.Controllers.ProductPictureController),
                typeof(StoreHost::Grand.Web.Store.Controllers.ProductPictureController),
                typeof(VendorHost::Grand.Web.Vendor.Controllers.ProductPictureController)
            }
            .SelectMany(type => type.Assembly.GetTypes())
            .Where(type => !type.IsAbstract && typeof(Controller).IsAssignableFrom(type) &&
                           type.GetCustomAttributes<PermissionAuthorizeAttribute>(true)
                               .Any(attribute => splitPermissions.Contains(attribute.Permission)))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(IsWrite)
                .Select(method => (Name: $"{type.FullName}.{method.Name}", Method: method)))
            .ToList();

        var unprotected = actions
            .Where(action => action.Method.GetCustomAttribute<PermissionAuthorizeActionAttribute>(true) == null)
            .Select(action => action.Name)
            .ToList();

        Assert.AreEqual(3, actions.Count(action => action.Method.Name == "ProductPictureAdd"));
        Assert.AreEqual(0, unprotected.Count, string.Join(", ", unprotected));
    }

    [TestMethod]
    [DataRow(typeof(Grand.Web.Admin.Controllers.ProductPictureController))]
    [DataRow(typeof(StoreHost::Grand.Web.Store.Controllers.ProductPictureController))]
    [DataRow(typeof(VendorHost::Grand.Web.Vendor.Controllers.ProductPictureController))]
    public void ProductPictureAdd_RequiresTheEditAction(Type controller)
    {
        var attribute = controller.GetMethod("ProductPictureAdd")!
            .GetCustomAttribute<PermissionAuthorizeActionAttribute>(true);

        Assert.AreEqual(PermissionActionName.Edit, attribute?.PermissionAction);
    }

    private static bool IsWrite(MethodInfo method) =>
        method.GetCustomAttributes(true).OfType<IActionHttpMethodProvider>()
            .SelectMany(provider => provider.HttpMethods)
            .Any(verb => verb is not ("GET" or "HEAD"));
}
