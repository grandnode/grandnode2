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
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Catalog;

[TestClass]
public class GetSearchAutoCompleteHandlerTests
{
    [TestMethod]
    public async Task Handle_AsksForProductsWithoutTheTotal_FromTheCachedIds()
    {
        //Arrange
        GetSearchProductsQuery? sent = null;
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetSearchProductsQuery>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<(IPagedList<Product>, IList<string>)> query, CancellationToken _) =>
                sent = (GetSearchProductsQuery)query)
            .ReturnsAsync((new PagedList<Product>(), (IList<string>)new List<string>()));
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.StoreContext.CurrentHost).Returns(new DomainHost { Url = "http://store/" });
        contextAccessor.Setup(c => c.WorkContext.CurrentCustomer).Returns(new Customer());
        var handler = new GetSearchAutoCompleteHandler(Mock.Of<IPictureService>(), Mock.Of<IBrandService>(),
            Mock.Of<ICategoryService>(), Mock.Of<IAclService>(), Mock.Of<ISearchTermService>(),
            Mock.Of<IBlogService>(), Mock.Of<IPricingService>(), Mock.Of<ITaxService>(), Mock.Of<IPriceFormatter>(),
            mediator.Object, contextAccessor.Object, Mock.Of<IPermissionService>(), new CatalogSettings(),
            new MediaSettings(), new BlogSettings(), new AccessControlConfig());
        //Act
        await handler.Handle(new GetSearchAutoComplete {
            Term = "shoe", Customer = new Customer(), Store = new Grand.Domain.Stores.Store { Id = "store" },
            Language = new Language { Id = "en" }, Currency = new Grand.Domain.Directory.Currency()
        }, CancellationToken.None);
        //Assert
        Assert.IsNotNull(sent);
        Assert.IsTrue(sent.SkipTotalCount);
        Assert.IsTrue(sent.CacheProductIds);
        Assert.AreEqual("en", sent.LanguageId);
    }
}
