using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.IO.Compression;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     A bundled product's download is zipped in memory, keeps every file, and uses up a download only once the
///     archive is built
/// </summary>
[TestClass]
public class DownloadControllerBundleTests
{
    private static readonly Guid ItemGuid = Guid.NewGuid();

    private readonly DownloadController _controller;
    private readonly OrderItem _orderItem;
    private readonly Mock<IOrderService> _orders = new();
    private readonly Mock<IDownloadService> _downloads = new();
    private readonly Mock<IProductService> _products = new();

    public DownloadControllerBundleTests()
    {
        _orderItem = new OrderItem { Id = "i1", OrderItemGuid = ItemGuid, ProductId = "bundle" };
        var order = new Order {
            Id = "o1", PaymentStatusId = PaymentStatus.Paid, PaidDateUtc = DateTime.UtcNow, OrderItems = { _orderItem }
        };
        _orders.Setup(x => x.GetOrderItemByGuid(ItemGuid)).ReturnsAsync(_orderItem);
        _orders.Setup(x => x.GetOrderByOrderItemId("i1")).ReturnsAsync(order);
        _orders.Setup(x => x.CountDownload("i1", 3)).ReturnsAsync(true);

        var bundle = new Product {
            Id = "bundle", Name = "Starter kit", ProductTypeId = ProductType.BundledProduct, IsDownload = true,
            DownloadId = "d-bundle", MaxNumberOfDownloads = 3,
            DownloadActivationTypeId = DownloadActivationType.WhenOrderIsPaid
        };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "c1" });
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "c2" });
        _products.Setup(x => x.GetProductById("bundle", It.IsAny<bool>())).ReturnsAsync(bundle);
        _products.Setup(x => x.GetProductById("c1", It.IsAny<bool>()))
            .ReturnsAsync(new Product { Id = "c1", IsDownload = true, DownloadId = "d-c1" });
        _products.Setup(x => x.GetProductById("c2", It.IsAny<bool>()))
            .ReturnsAsync(new Product { Id = "c2", IsDownload = true, DownloadId = "d-c2" });

        _downloads.Setup(x => x.GetDownloadById("d-bundle")).ReturnsAsync(File("readme", [1]));
        //two components whose files were uploaded under the same name
        _downloads.Setup(x => x.GetDownloadById("d-c1")).ReturnsAsync(File("manual", [2]));
        _downloads.Setup(x => x.GetDownloadById("d-c2")).ReturnsAsync(File("manual", [3]));

        _controller = new DownloadController(_downloads.Object, _products.Object, _orders.Object,
            Mock.Of<IMerchandiseReturnService>(), Mock.Of<IContextAccessor>(),
            Mock.Of<IRequestTranslationService>(x =>
                x.GetResource("DownloadableProducts.ReachedMaximumNumber") == "Reached the maximum of {0}"),
            new CustomerSettings { DownloadableProductsValidateUser = false }, Mock.Of<IGroupService>(),
            Mock.Of<IGuestOrderGrantService>());
    }

    private static Download File(string name, byte[] binary)
    {
        return new Download { DownloadBinary = binary, Filename = name, Extension = ".pdf" };
    }

    private static Dictionary<string, byte> Entries(FileStreamResult result)
    {
        using var archive = new ZipArchive(result.FileStream, ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(x => x.FullName, x =>
        {
            using var content = new MemoryStream();
            using (var stream = x.Open())
                stream.CopyTo(content);
            return content.ToArray().Single();
        });
    }

    [TestMethod]
    public async Task GetDownload_Bundle_ZipsEveryFileUnderADistinctName()
    {
        var result = (FileStreamResult)await _controller.GetDownload(ItemGuid);

        Assert.AreEqual("application/zip", result.ContentType);
        Assert.AreEqual("Starter kit.zip", result.FileDownloadName);
        CollectionAssert.AreEquivalent(new Dictionary<string, byte> {
            ["readme.pdf"] = 1, ["manual.pdf"] = 2, ["manual (2).pdf"] = 3
        }, Entries(result));
        _orders.Verify(x => x.CountDownload("i1", 3), Times.Once);
        _orders.Verify(x => x.UpdateOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task GetDownload_FileNameWithFolders_ZippedUnderItsNameAlone()
    {
        _downloads.Setup(x => x.GetDownloadById("d-c1")).ReturnsAsync(File(@"..\..\manual-a", [2]));
        _downloads.Setup(x => x.GetDownloadById("d-c2")).ReturnsAsync(File("../..", [3]));

        var result = (FileStreamResult)await _controller.GetDownload(ItemGuid);

        CollectionAssert.AreEquivalent(new Dictionary<string, byte> {
            ["readme.pdf"] = 1, ["manual-a.pdf"] = 2, ["...pdf"] = 3
        }, Entries(result));
    }

    [TestMethod]
    public async Task GetDownload_LimitReachedWhileArchiveWasBuilt_Refused()
    {
        //another download took the last allowed one in the meantime
        _orders.Setup(x => x.CountDownload("i1", 3)).ReturnsAsync(false);

        var result = await _controller.GetDownload(ItemGuid);

        Assert.AreEqual("Reached the maximum of 3", ((ContentResult)result).Content);
    }

    [TestMethod]
    public async Task GetDownload_BundleArchiveFails_DoesNotUseUpADownload()
    {
        _products.Setup(x => x.GetProductById("c2", It.IsAny<bool>())).ThrowsAsync(new IOException());

        await Assert.ThrowsExactlyAsync<IOException>(() => _controller.GetDownload(ItemGuid));

        _orders.Verify(x => x.CountDownload(It.IsAny<string>(), It.IsAny<int?>()), Times.Never);
    }
}
