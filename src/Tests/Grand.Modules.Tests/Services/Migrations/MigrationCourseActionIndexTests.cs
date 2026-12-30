using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Domain.Courses;
using Grand.Module.Migration.Migrations._2._5;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationCourseActionIndexTests
{
    private readonly Mock<IDatabaseContext> _context = new();
    private readonly LiteDBRepositoryMock<CourseAction> _repository = new();
    private IServiceProvider _serviceProvider;

    public MigrationCourseActionIndexTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRepository<CourseAction>>(_repository);
        services.AddSingleton(_context.Object);
        services.AddSingleton<ILogger<MigrationCourseActionIndex>>(NullLogger<MigrationCourseActionIndex>.Instance);
        _serviceProvider = services.BuildServiceProvider();
    }

    [TestMethod]
    public async Task UpgradeProcess_CreatesCustomerAndLessonIndex()
    {
        Assert.IsTrue(await new MigrationCourseActionIndex().UpgradeProcess(_serviceProvider));

        _context.Verify(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<CourseAction>>(),
            "CustomerId_LessonId", false), Times.Once);
    }

    [TestMethod]
    public async Task UpgradeProcess_IndexFails_ReturnsFalse()
    {
        _context.Setup(x => x.CreateIndex(_repository, It.IsAny<OrderBuilder<CourseAction>>(),
            "CustomerId_LessonId", false)).ThrowsAsync(new InvalidOperationException());

        Assert.IsFalse(await new MigrationCourseActionIndex().UpgradeProcess(_serviceProvider));
    }
}
