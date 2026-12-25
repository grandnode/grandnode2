using Grand.Data;
using Grand.Domain.Courses;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationCourseActionIndex : IMigration
{
    private const string IndexName = "CustomerId_LessonId";

    public int Priority => 1;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("c274b583-e477-4e10-b6a6-cb5781c24191");
    public string Name => "Index on CourseAction customer + lesson 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<CourseAction>>();
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationCourseActionIndex>>();

        try
        {
            //the course pages read a customer's progress lesson by lesson
            await databaseContext.CreateIndex(repository,
                OrderBuilder<CourseAction>.Create().Ascending(x => x.CustomerId).Ascending(x => x.LessonId),
                IndexName);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - CourseActionIndex (2.5)");
            return false;
        }

        return true;
    }
}
