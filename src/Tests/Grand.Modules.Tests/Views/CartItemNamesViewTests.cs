using Grand.Modules.Tests.Installer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Modules.Tests.Views;

/// <summary>
///     Vendor and warehouse names are plain text, so the cart shows them as text and never as markup. Rendering a
///     Razor view needs the whole application, so the markup itself is checked.
/// </summary>
[TestClass]
public class CartItemNamesViewTests
{
    [TestMethod]
    [DataRow("ShoppingCart/Partials/CartSummary.cshtml", "item.VendorName")]
    [DataRow("ShoppingCart/Partials/CartSummary.cshtml", "item.WarehouseName")]
    [DataRow("Checkout/Partials/Summary.cshtml", "item.VendorName")]
    [DataRow("Checkout/Partials/Summary.cshtml", "item.WarehouseName")]
    public void Names_AreShownAsText(string view, string name)
    {
        var markup = File.ReadAllText(Path.Combine(RepositoryPaths.Root, "src", "Web", "Grand.Web", "Views", view));

        Assert.IsFalse(markup.Contains($"v-html=\"{name}\""), $"{view} shows {name} as markup");
        Assert.IsTrue(markup.Contains($"{{{{{name}}}}}"), $"{view} does not show {name}");
    }
}
