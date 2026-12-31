using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Directory;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Cms;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Catalog;
using Grand.Domain;
using Grand.Domain.Blogs;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Features.Handlers.Catalog;
using Grand.Web.Features.Models.Catalog;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Catalog;

[TestClass]
public class GetSearchAutoCompleteLinkTests
{
    [TestMethod]
    [DataRow("M&M", "M%26M")]
    [DataRow("C# book", "C%23%20book")]
    [DataRow("C++", "C%2B%2B")]
    public async Task Handle_BrandAndCategoryLinks_KeepTheWholeTerm(string term, string encoded)
    {
        //Arrange
        var product = new Product { Name = "Book", SeName = "book", BrandId = "brand" };
        product.ProductCategories.Add(new ProductCategory { CategoryId = "category" });
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetSearchProductsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new PagedList<Product> { product }, (IList<string>)new List<string>()));
        mediator.Setup(m => m.Send(It.IsAny<GetProductReviewOverview>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductReviewOverviewModel());
        var brandService = new Mock<IBrandService>();
        brandService.Setup(b => b.GetBrandById("brand")).ReturnsAsync(new Brand { Name = "Brand", Published = true });
        var categoryService = new Mock<ICategoryService>();
        categoryService.Setup(c => c.GetCategoryById("category"))
            .ReturnsAsync(new Category { Name = "Category", Published = true });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.StoreContext.CurrentHost).Returns(new DomainHost { Url = "http://store/" });
        contextAccessor.Setup(c => c.WorkContext.CurrentCustomer).Returns(new Customer());
        var handler = new GetSearchAutoCompleteHandler(Mock.Of<IPictureService>(), brandService.Object,
            categoryService.Object, Mock.Of<IAclService>(), Mock.Of<ISearchTermService>(), Mock.Of<IBlogService>(),
            Mock.Of<IPricingService>(), Mock.Of<ITaxService>(), Mock.Of<IPriceFormatter>(), mediator.Object,
            contextAccessor.Object, Mock.Of<IPermissionService>(), new CatalogSettings(), new MediaSettings(),
            new BlogSettings(), new AccessControlConfig { IgnoreAcl = true, IgnoreStoreLimitations = true });
        //Act
        var result = await handler.Handle(new GetSearchAutoComplete {
            Term = term, Customer = new Customer(), Store = new Grand.Domain.Stores.Store { Id = "store" },
            Language = new Language { Id = "en" }, Currency = new Grand.Domain.Directory.Currency()
        }, CancellationToken.None);
        //Assert
        Assert.AreEqual($"http://store/search?q={encoded}&adv=true&brand=brand",
            result.Single(x => x.SearchType == "Brand").Url);
        Assert.AreEqual($"http://store/search?q={encoded}&adv=true&cid=category",
            result.Single(x => x.SearchType == "Category").Url);
    }
}
