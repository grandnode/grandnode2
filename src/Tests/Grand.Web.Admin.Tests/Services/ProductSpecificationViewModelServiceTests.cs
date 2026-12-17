using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class ProductSpecificationViewModelServiceTests
{
    private readonly ProductSpecificationViewModelService _service = new(
        new Mock<ISpecificationAttributeService>().Object, new Mock<IEnumTranslationService>().Object);

    private static Product ProductWith(SpecificationAttributeType type, string value)
    {
        var product = new Product { Id = "p1" };
        product.ProductSpecificationAttributes.Add(new ProductSpecificationAttribute {
            Id = "a1", AttributeTypeId = type, CustomName = "Link", CustomValue = value
        });
        return product;
    }

    [TestMethod]
    [DataRow(SpecificationAttributeType.Hyperlink)]
    [DataRow(SpecificationAttributeType.CustomText)]
    [DataRow(SpecificationAttributeType.CustomHtmlText)]
    public async Task CustomValue_IsHtmlEncoded(SpecificationAttributeType type)
    {
        var models = await _service.PrepareProductSpecificationAttributeModel(
            ProductWith(type, "<img src=x onerror=alert(1)>"));

        Assert.AreEqual("&lt;img src=x onerror=alert(1)&gt;", models.Single().ValueRaw);
    }

    [TestMethod]
    public async Task Hyperlink_LegitimateValue_IsShownAsBefore()
    {
        var models = await _service.PrepareProductSpecificationAttributeModel(
            ProductWith(SpecificationAttributeType.Hyperlink, "https://grandnode.com/page"));

        Assert.AreEqual("https://grandnode.com/page", models.Single().ValueRaw);
    }
}
