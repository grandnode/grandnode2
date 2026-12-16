using System.Runtime.CompilerServices;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

[assembly: InternalsVisibleTo("Grand.Web.Common.Tests")]

namespace Grand.Web.Common.Infrastructure;

public class BackgroundServiceTask : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ScheduleTaskRunner _runner;
    private readonly ILogger<BackgroundServiceTask> _logger;
    private readonly AppConfig _appConfig;
    private readonly string Name;

    public BackgroundServiceTask(string name, IServiceScopeFactory scopeFactory, ScheduleTaskRunner runner,
        ILogger<BackgroundServiceTask> logger, AppConfig appConfig)
    {
        Name = name;
        _scopeFactory = scopeFactory;
        _runner = runner;
        _logger = logger;
        _appConfig = appConfig;
    }

    internal enum ScheduleAction
    {
        //task missing, disabled, pinned to another instance, or still running elsewhere -
        //all reversible, poll again later
        Retry,
        //enabled, due, and not running elsewhere - claim and execute
        RunNow,
        //enabled, but not due yet - sleep until it is
        WaitForNextRun
    }

    internal readonly record struct ScheduleDecision(ScheduleAction Action, TimeSpan Delay);

    /// <summary>
    /// Pure decision of what the loop should do this iteration and how long to sleep
    /// afterward. Deliberately has no side effects and no terminal outcome - every branch
    /// resolves to a delay-and-retry, never to "stop the loop" - so the reversible states
    /// (task not seeded yet, disabled, leased elsewhere) can never end the loop for good.
    /// </summary>
    /// <param name="task">Task as read from the database</param>
    /// <param name="machineName">Name of the machine (container hostname, pod name)</param>
    /// <param name="instanceName">Configured Application:InstanceName, empty when not set</param>
    /// <param name="utcNow">Current time</param>
    internal static ScheduleDecision Decide(ScheduleTask? task, string machineName, string? instanceName,
        DateTime utcNow)
    {
        if (task == null)
            return new ScheduleDecision(ScheduleAction.Retry, TimeSpan.FromMinutes(1));

        var timeInterval = TimeSpan.FromMinutes(task.TimeInterval > 0 ? task.TimeInterval : 1);

        if (!task.Enabled || !IsPinnedToThisInstance(task.LeasedByMachineName, machineName, instanceName))
            return new ScheduleDecision(ScheduleAction.Retry, timeInterval);

        //LiteDB returns dates as local time - compared with utcNow, they must be UTC
        if (task.LastStartUtc.HasValue)
        {
            var nextRunUtc = task.LastStartUtc.Value.ToUniversalTime().AddMinutes(task.TimeInterval);
            //the exact remaining time, not whole minutes - truncating it turned the last
            //minute before every run into a delay-free loop of database reads
            if (utcNow < nextRunUtc)
                return new ScheduleDecision(ScheduleAction.WaitForNextRun, nextRunUtc - utcNow);
        }

        //the previous run is still executing on another instance - come back when its lease runs out
        var leasedUntilUtc = task.LeasedUntilUtc?.ToUniversalTime();
        if (leasedUntilUtc > utcNow)
            return new ScheduleDecision(ScheduleAction.Retry, leasedUntilUtc.Value - utcNow);

        return new ScheduleDecision(ScheduleAction.RunNow, timeInterval);
    }

    /// <summary>
    /// A task pinned to a machine runs only on the instance with that name. Container hostnames
    /// change on every deployment, so the configured instance name is accepted too - and it can be
    /// shared by several instances, which then compete for the run like unpinned ones.
    /// </summary>
    private static bool IsPinnedToThisInstance(string? leasedByMachineName, string machineName, string? instanceName)
    {
        if (string.IsNullOrEmpty(leasedByMachineName))
            return true;

        return string.Equals(leasedByMachineName, machineName, StringComparison.OrdinalIgnoreCase) ||
               (!string.IsNullOrEmpty(instanceName) &&
                string.Equals(leasedByMachineName, instanceName, StringComparison.OrdinalIgnoreCase));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
            try
            {
                ScheduleTask? task;
                using (var scope = _scopeFactory.CreateScope())
                    task = await scope.ServiceProvider.GetRequiredService<IScheduleTaskService>().GetTaskByName(Name);
                var decision = Decide(task, Environment.MachineName, _appConfig.InstanceName, DateTime.UtcNow);

                if (task == null)
                    _logger.LogInformation("Task {TaskName} is not exists in the database", Name);
                else if (decision.Action == ScheduleAction.RunNow)
                    await RunTask(task, stoppingToken);

                //every branch above falls through to here - the loop always sleeps and
                //retries, it never exits on its own (only cancellation ends it)
                await Task.Delay(decision.Delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                //application shutdown - not a task failure
            }
            catch (Exception exc)
            {
                _logger.LogError(exc, "Unhandled error in the background loop for task {TaskName}", Name);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
    }

    private async Task RunTask(ScheduleTask task, CancellationToken stoppingToken)
    {
        //the run is claimed, so it never overlaps a run of the task on another instance or one started from
        //the admin panel; a failed run disables the task when it stops on errors. The implementation is
        //registered - a loop is started only for registered tasks
        var result = await _runner.Run(task, task.StopOnError, stoppingToken);
        //another instance executes this run - check again on the next interval
        if (result is { Claimed: false } && _logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug("Task {TaskName} claimed by another instance, skipping", Name);
    }
}
