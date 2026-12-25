using Grand.Business.Messages.DotLiquidDrops;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Messages.Tests.DotLiquidDrops;

[TestClass]
public class LiquidProductFlagTests
{
    [TestMethod]
    [DataRow("de", "Neu")]
    [DataRow("fr", "New")]
    public void ProductFlags_UseMessageLanguageAndFallBackToDefault(string languageId, string expected)
    {
        var product = new Product { Flag = "New" };
        product.Locales.Add(new TranslationEntity { LanguageId = "de", LocaleKey = nameof(Product.Flag), LocaleValue = "Neu" });
        var language = new Language { Id = languageId };
        var store = new Store { Url = "https://example.org/" };
        var host = new DomainHost { Url = store.Url };

        Assert.AreEqual(expected, new LiquidProduct(product, language, store, host).Flag);
        Assert.AreEqual(expected, new LiquidOrderItem(new OrderItem(), product, language, store, host, null).ProductFlag);
    }
}
