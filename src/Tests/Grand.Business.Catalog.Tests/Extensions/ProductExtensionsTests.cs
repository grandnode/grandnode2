using Grand.Domain.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Catalog.Tests.Extensions;

[TestClass]
public class ProductExtensionsTests
{
    [TestMethod]
    public void Can_parse_allowed_quantities()
    {
        //simple parsing witohut unallowed word-characters
        var product = new Product { AllowedQuantities = "1,3,42,1,dsad,123,d22,d,122223" };

        var result = product.ParseAllowedQuantities();
        Assert.HasCount(6, result);
        Assert.AreEqual(1, result[0]);
        Assert.AreEqual(3, result[1]);
        Assert.AreEqual(42, result[2]);
        Assert.AreEqual(1, result[3]);
        Assert.AreEqual(123, result[4]);
        Assert.AreEqual(122223, result[5]);
    }

    [TestMethod]
    public void CanBeBundleComponent_SimpleProduct_True()
    {
        Assert.IsTrue(new Product { ProductTypeId = ProductType.SimpleProduct }.CanBeBundleComponent());
    }

    [TestMethod]
    [DataRow(ProductType.GroupedProduct, false, false, false)]
    [DataRow(ProductType.Reservation, false, false, false)]
    [DataRow(ProductType.BundledProduct, false, false, false)]
    [DataRow(ProductType.Auction, false, false, false)]
    [DataRow(ProductType.SimpleProduct, true, false, false)]
    [DataRow(ProductType.SimpleProduct, false, true, false)]
    [DataRow(ProductType.SimpleProduct, false, false, true)]
    public void CanBeBundleComponent_NotPlainSimpleProduct_False(ProductType productType, bool isGiftVoucher,
        bool isRecurring, bool enteredPrice)
    {
        var product = new Product {
            ProductTypeId = productType, IsGiftVoucher = isGiftVoucher, IsRecurring = isRecurring,
            EnteredPrice = enteredPrice
        };

        Assert.IsFalse(product.CanBeBundleComponent());
    }
}