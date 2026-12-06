using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Domain.Documents;
using Grand.Module.Migration.Migrations._2._5;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationDocumentIndexesTests
{
    private readonly Mock<IDatabaseContext> _context = new();
    private readonly LiteDBRepositoryMock<Document> _repository = new();
    private IServiceProvider _serviceProvider;

    public MigrationDocumentIndexesTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRepository<Document>>(_repository);
        services.AddSingleton(_context.Object);
        services.AddSingleton<ILogger<MigrationDocumentIndexes>>(NullLogger<MigrationDocumentIndexes>.Instance);
        _serviceProvider = services.BuildServiceProvider();
    }

    [TestMethod]
    public async Task UpgradeProcess_CreatesCustomerAndReferenceIndexes()
    {
        Assert.IsTrue(await new MigrationDocumentIndexes().UpgradeProcess(_serviceProvider));

        _context.Verify(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<Document>>(),
            "CustomerId_DisplayOrder", false), Times.Once);
        _context.Verify(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<Document>>(),
            "ReferenceId_ObjectId", false), Times.Once);
    }

    [TestMethod]
    public async Task UpgradeProcess_IndexFails_ReturnsFalse()
    {
        _context.Setup(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<Document>>(),
            "CustomerId_DisplayOrder", false)).ThrowsAsync(new InvalidOperationException());

        Assert.IsFalse(await new MigrationDocumentIndexes().UpgradeProcess(_serviceProvider));
    }
}
