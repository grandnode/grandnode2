using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Domain.Catalog;
using Grand.Module.Migration.Migrations._2._5;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationProductPriceHistoryIndexTests
{
    private readonly Mock<IDatabaseContext> _context = new();
    private readonly LiteDBRepositoryMock<ProductPriceHistory> _repository = new();
    private IServiceProvider _serviceProvider;

    public MigrationProductPriceHistoryIndexTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRepository<ProductPriceHistory>>(_repository);
        services.AddSingleton(_context.Object);
        services.AddSingleton<ILogger<MigrationProductPriceHistoryIndex>>(
            NullLogger<MigrationProductPriceHistoryIndex>.Instance);
        _serviceProvider = services.BuildServiceProvider();
    }

    [TestMethod]
    public async Task UpgradeProcess_CreatesProductAndDateIndex()
    {
        Assert.IsTrue(await new MigrationProductPriceHistoryIndex().UpgradeProcess(_serviceProvider));

        _context.Verify(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<ProductPriceHistory>>(),
            "ProductId_CreatedOnUtc", false), Times.Once);
    }

    [TestMethod]
    public async Task UpgradeProcess_IndexFails_ReturnsFalse()
    {
        _context.Setup(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<ProductPriceHistory>>(),
            "ProductId_CreatedOnUtc", false)).ThrowsAsync(new InvalidOperationException());

        Assert.IsFalse(await new MigrationProductPriceHistoryIndex().UpgradeProcess(_serviceProvider));
    }
}
