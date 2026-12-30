extern alias StoreHost;
extern alias VendorHost;

using System.Reflection;
using System.Text.RegularExpressions;
using Grand.Web.Admin.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Admin.Tests.Controllers;

/// <summary>
///     Admin, Store and Vendor actions that change state accept POST only: the antiforgery filter
///     validates POST requests, never GET.
/// </summary>
[TestClass]
public class AdminActionHttpMethodTests
{
    //a word of the action name that says it writes. "Edit" is left out: an edit page is a GET that
    //renders the form, and its save is a POST, often under another name
    private static readonly HashSet<string> WriteWords = [
        "Add", "Apply", "Approve", "Assign", "Cancel", "Capture", "Change", "Clear", "Copy", "Create",
        "Delete", "Disable", "Enable", "Generate", "Import", "Insert", "Install", "Mark", "Publish",
        "Refund", "Remove", "Reset", "Restart", "Run", "Save", "Send", "Set", "Uninstall", "Update",
        "Upload", "Void"
    ];

    //actions whose name reads as a write but which stay reachable by GET, with the reason
    private static readonly Dictionary<string, string> Allowed = new() {
        //the panel's display language: a preference of the signed-in user, like the storefront selector
        ["HomeController.SetLanguage"] = "user interface preference",
        //made POST-only together with the change to how a manual run claims the task
        ["ScheduleTaskController.RunNow"] = "handled separately"
    };

    private static readonly Assembly[] HostAssemblies = [
        typeof(SystemController).Assembly,
        typeof(StoreHost::Grand.Web.Store.Controllers.HomeController).Assembly,
        typeof(VendorHost::Grand.Web.Vendor.Controllers.HomeController).Assembly
    ];

    private static readonly Regex Words = new("[A-Z][a-z0-9]*", RegexOptions.Compiled);

    [TestMethod]
    public void StateChangingActions_AcceptPostOnly()
    {
        var offenders = new List<string>();
        foreach (var controller in HostAssemblies.SelectMany(a => a.GetTypes()).Where(IsController))
        {
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(IsAction).ToList();
            foreach (var action in actions.Where(AcceptsGet))
            {
                var name = ActionName(action);
                if (!Words.Matches(name).Any(word => WriteWords.Contains(word.Value))) continue;
                //the GET half of a pair renders the form the POST half saves
                if (actions.Any(other => other != action && ActionName(other) == name && !AcceptsGet(other))) continue;
                //a popup GET renders the window; what it selects is posted to another action
                if (name.EndsWith("Popup", StringComparison.Ordinal)) continue;
                if (Allowed.ContainsKey($"{controller.Name}.{name}")) continue;
                offenders.Add($"{controller.FullName}.{name}");
            }
        }

        Assert.AreEqual(0, offenders.Count,
            "These actions change state but answer a GET; add [HttpPost] and post to them with the antiforgery token: "
            + string.Join(", ", offenders.Distinct().Order()));
    }

    [TestMethod]
    [DataRow(typeof(TaxController), nameof(TaxController.MarkAsPrimaryProvider))]
    [DataRow(typeof(StoreHost::Grand.Web.Store.Controllers.TaxController), "MarkAsPrimaryProvider")]
    [DataRow(typeof(SystemController), nameof(SystemController.ClearCache))]
    [DataRow(typeof(EmailAccountController), nameof(EmailAccountController.MarkAsDefaultEmail))]
    [DataRow(typeof(HomeController), nameof(HomeController.ChangeStore))]
    [DataRow(typeof(CustomerController), nameof(CustomerController.SendEmail))]
    [DataRow(typeof(StoreHost::Grand.Web.Store.Controllers.CustomerController), "SendEmail")]
    [DataRow(typeof(BlogController), nameof(BlogController.DeleteProduct))]
    [DataRow(typeof(StoreHost::Grand.Web.Store.Controllers.BlogController), "DeleteProduct")]
    public void Action_AcceptsPostOnly(Type controller, string actionName)
    {
        var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => IsAction(m) && ActionName(m) == actionName).ToList();
        Assert.AreNotEqual(0, actions.Count, $"{controller.Name}.{actionName} not found");
        foreach (var action in actions)
            Assert.IsFalse(AcceptsGet(action), $"{controller.Name}.{actionName} answers a GET");
    }

    private static bool IsController(Type type) =>
        type is { IsClass: true, IsAbstract: false, IsPublic: true } && typeof(ControllerBase).IsAssignableFrom(type);

    private static bool IsAction(MethodInfo method) =>
        !method.IsSpecialName && !method.IsGenericMethodDefinition && !method.IsAbstract
        && method.DeclaringType != typeof(object)
        && method.Name != nameof(IDisposable.Dispose)
        && !method.IsDefined(typeof(NonActionAttribute), true);

    private static string ActionName(MethodInfo method) =>
        method.GetCustomAttribute<ActionNameAttribute>(true)?.Name ?? method.Name;

    private static bool AcceptsGet(MethodInfo method)
    {
        var verbs = method.GetCustomAttributes(true).OfType<IActionHttpMethodProvider>().ToList();
        //no verb attribute: the action answers every method, GET included
        return verbs.Count == 0 || verbs.Any(v => v.HttpMethods.Contains("GET", StringComparer.OrdinalIgnoreCase));
    }
}
