using Grand.Data;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.SharedKernel;

namespace Grand.Module.Installer.Services;

/// <summary>
///     Marks the database while an installation runs. An installation that failed, or was stopped halfway, leaves the
///     mark behind, and only then may the next one remove what it finds: without the mark the tables belong to an
///     installed store or to another application
/// </summary>
public static class UnfinishedInstallation
{
    public static async Task<bool> IsLeftIn(IDatabaseContext dbContext)
    {
        return (await dbContext.GetTableNames()).Contains(nameof(InstallationMark));
    }

    /// <summary>
    ///     Removes the tables an unfinished installation left and marks the database for a new one. Tables of the same
    ///     names without the mark stop the installation, before it writes anything
    /// </summary>
    public static async Task Start(IDatabaseContext dbContext, IRepository<InstallationMark> markRepository)
    {
        var tables = await dbContext.GetTableNames();
        var entityTables = tables.Intersect(EntityTableNames()).ToList();

        if (tables.Contains(nameof(InstallationMark)))
            foreach (var table in entityTables)
                await dbContext.DeleteTable(table);
        else if (entityTables.Count > 0)
            throw new GrandException(
                $"The database is not empty, it already holds: {string.Join(", ", entityTables)}. Choose different database.");
        else
            await markRepository.InsertAsync(new InstallationMark { StartedOnUtc = DateTime.UtcNow });
    }

    public static Task Finish(IDatabaseContext dbContext)
    {
        return dbContext.DeleteTable(nameof(InstallationMark));
    }

    private static IEnumerable<string> EntityTableNames()
    {
        return typeof(GrandNodeVersion).Assembly.GetTypes()
            .Where(x => x is { IsClass: true, IsAbstract: false } && x.IsSubclassOf(typeof(BaseEntity)))
            .Select(x => x.Name);
    }
}

/// <summary>
///     The record of a running installation
/// </summary>
public class InstallationMark : BaseEntity
{
    public DateTime StartedOnUtc { get; set; }
}
