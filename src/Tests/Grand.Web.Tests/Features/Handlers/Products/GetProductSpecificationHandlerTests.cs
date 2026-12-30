using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Web.Features.Handlers.Products;
using Grand.Web.Features.Models.Products;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Products;

[TestClass]
public class GetProductSpecificationHandlerTests
{
    private readonly GetProductSpecificationHandler _handler =
        new(new Mock<ISpecificationAttributeService>().Object);

    private async Task<string?> HyperlinkValue(string value)
    {
        var product = new Product();
        product.ProductSpecificationAttributes.Add(new ProductSpecificationAttribute {
            AttributeTypeId = SpecificationAttributeType.Hyperlink,
            CustomValue = value,
            ShowOnProductPage = true
        });

        var result = await _handler.Handle(
            new GetProductSpecification { Product = product, Language = new Language() }, CancellationToken.None);
        return result.Single().ValueRaw;
    }

    [TestMethod]
    public async Task Handle_HttpsHyperlink_RendersEncodedLink()
    {
        Assert.AreEqual("<a href='https://example.com/?a=1&amp;b=2' target='_blank'>https://example.com/?a=1&amp;b=2</a>",
            await HyperlinkValue("https://example.com/?a=1&b=2"));
    }

    [TestMethod]
    public async Task Handle_HyperlinkBreakingOutOfAttribute_IsEncoded()
    {
        Assert.AreEqual(
            "<a href='https://example.com/&#39;onmouseover=&#39;alert(1)' target='_blank'>https://example.com/&#39;onmouseover=&#39;alert(1)</a>",
            await HyperlinkValue("https://example.com/'onmouseover='alert(1)"));
    }

    [TestMethod]
    public async Task Handle_JavascriptHyperlink_RendersTextOnly()
    {
        Assert.AreEqual("javascript:alert(1)", await HyperlinkValue("javascript:alert(1)"));
    }
}
