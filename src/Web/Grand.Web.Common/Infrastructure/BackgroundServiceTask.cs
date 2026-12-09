using System.Runtime.CompilerServices;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

[assembly: InternalsVisibleTo("Grand.Web.Common.Tests")]

namespace Grand.Web.Common.Infrastructure;

public class BackgroundServiceTask : BackgroundService
{
    //unique per process - pod/machine names are not stable across scaling, so a random
    //id generated at startup is all that is needed to tell instances apart
    private static readonly string InstanceId = Guid.NewGuid().ToString("N");

    private readonly IServiceProvider _serviceProvider;
    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _leaseRenewInterval;
    private readonly string Name;

    public BackgroundServiceTask(string name, IServiceProvider serviceProvider)
        : this(name, serviceProvider, LeaseRenewInterval)
    {
    }

    internal BackgroundServiceTask(string name, IServiceProvider serviceProvider, TimeSpan leaseRenewInterval,
        TimeSpan? leaseDuration = null)
    {
        Name = name;
        _serviceProvider = serviceProvider;
        _leaseRenewInterval = leaseRenewInterval;
        _leaseDuration = leaseDuration ?? LeaseDuration;
    }

    //how long a claimed run blocks other instances; the running instance renews it while the
    //task executes, so it only runs out when that instance dies without finishing the run
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan LeaseRenewInterval = TimeSpan.FromMinutes(1);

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
        //resolved once from the root provider (not the per-iteration scope) so it also
        //survives to log failures raised before/around a scope, e.g. in the outer catch
        var logger = _serviceProvider.GetRequiredService<ILogger<BackgroundServiceTask>>();
        var instanceName = _serviceProvider.GetService<AppConfig>()?.InstanceName;

        while (!stoppingToken.IsCancellationRequested)
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var serviceProvider = scope.ServiceProvider;
                var scheduleTaskService = serviceProvider.GetRequiredService<IScheduleTaskService>();
                var task = await scheduleTaskService.GetTaskByName(Name);
                var decision = Decide(task, Environment.MachineName, instanceName, DateTime.UtcNow);

                if (task == null)
                    logger.LogInformation("Task {TaskName} is not exists in the database", Name);
                else if (decision.Action != ScheduleAction.Retry)
                    await RunTask(serviceProvider, scheduleTaskService, task,
                        decision.Action == ScheduleAction.RunNow, logger, stoppingToken);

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
                logger.LogError(exc, "Unhandled error in the background loop for task {TaskName}", Name);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
    }

    private async Task RunTask(IServiceProvider serviceProvider, IScheduleTaskService scheduleTaskService,
        ScheduleTask task, bool due, ILogger logger, CancellationToken stoppingToken)
    {
        //the task, and the settings injected into it, are resolved before the store context is set,
        //so with the global settings - read here, as the container cannot wait for a query
        await serviceProvider.GetRequiredService<ISettingService>().LoadStoreSettings("");

        var scheduleTask =serviceProvider.GetRequiredKeyedService<IScheduleTask>(task.ScheduleTaskName);
        if (scheduleTask != null)
        {
            if (!due)
                return;

            //claim this run atomically - when several instances race,
            //only one wins and executes the task (no duplicated e-mails etc.)
            var runStartUtc = DateTime.UtcNow;
            var claimed = await scheduleTaskService.TryClaimTaskRun(task.Id, task.LastStartUtc,
                runStartUtc, runStartUtc.Add(_leaseDuration), InstanceId);
            if (claimed)
            {
                var succeeded = false;
                var stopped = false;

                //keeps other instances off the task while it runs, even past its next due time.
                //Its token is also the task's: cancelled on shutdown and when the lease is lost
                using var leaseCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                var leaseRenewal = RenewLease(task.Id, runStartUtc.Add(_leaseDuration), logger, leaseCts);
                try
                {
                    //assign current customer (background task) / current store (from task).
                    //Set in this frame, not in an awaited helper: AsyncLocal values written inside
                    //an async method are discarded when it returns, so Execute would see null
                    var contextAccessor = serviceProvider.GetRequiredService<IContextAccessor>();
                    var (storeContext, workContext) = await InitializeContext(serviceProvider, task);
                    contextAccessor.StoreContext = storeContext;
                    contextAccessor.WorkContext = workContext;

                    logger.LogInformation("Task {TaskName} execute", Name);
                    await scheduleTask.Execute(leaseCts.Token);
                    succeeded = true;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    //application shutdown - not a task error. The run is still completed below, so its
                    //lease is released and another instance need not wait for it to run out
                    stopped = true;
                    logger.LogInformation("Task {TaskName} stopped: the application is shutting down", Name);
                }
                catch (OperationCanceledException exc) when (leaseCts.IsCancellationRequested)
                {
                    //the lease was lost - another instance may run the task now, so this run stopped.
                    //Not a task error, so it never disables the task
                    stopped = true;
                    logger.LogWarning(exc, "Task {TaskName} stopped: its lease was lost", Name);
                }
                catch (Exception exc)
                {
                    logger.LogError(exc,
                        "Error while running the \'{TaskScheduleTaskName}\' schedule task",
                        task.ScheduleTaskName);
                }
                finally
                {
                    await leaseCts.CancelAsync();
                    await leaseRenewal;
                }

                //the run is over - record its result and release the lease for the next one.
                //Not a write of the whole entity: that would revert changes saved in the admin
                //during the run, and - if the lease ran out and another instance took the task
                //over - overwrite that instance's claim, letting a third one start
                await scheduleTaskService.CompleteTaskRun(task.Id, InstanceId, succeeded, DateTime.UtcNow,
                    !succeeded && !stopped && task.StopOnError);
            }
            else
            {
                //another instance executes this run - check again on the next interval
                if (logger.IsEnabled(LogLevel.Debug))
                    logger.LogDebug("Task {TaskName} claimed by another instance, skipping", Name);
            }
        }
        else
        {
            task.Enabled = !task.StopOnError;
            task.LastNonSuccessEndUtc = DateTime.UtcNow;
            logger.LogError("Type {TaskName} is not registered", Name);
            await scheduleTaskService.UpdateTask(task);
        }
    }

    /// <summary>
    /// Extends the lease of the claimed run until cancelled. Uses its own scope: it runs alongside
    /// the task, which keeps using the iteration's scope. A renewal that throws is only logged - the
    /// lease is several renewals long. The run is cancelled when another instance holds the lease,
    /// or when renewals kept failing and the next one would come too late: once the lease runs out
    /// another instance may claim the task, and the two must not run side by side.
    /// </summary>
    private async Task RenewLease(string taskId, DateTime leasedUntilUtc, ILogger logger,
        CancellationTokenSource leaseCts)
    {
        var cancellationToken = leaseCts.Token;
        while (!cancellationToken.IsCancellationRequested)
            try
            {
                await Task.Delay(_leaseRenewInterval, cancellationToken);

                using var scope = _serviceProvider.CreateScope();
                var scheduleTaskService = scope.ServiceProvider.GetRequiredService<IScheduleTaskService>();
                var renewedUntilUtc = DateTime.UtcNow.Add(_leaseDuration);
                if (await scheduleTaskService.RenewTaskLease(taskId, InstanceId, renewedUntilUtc))
                {
                    leasedUntilUtc = renewedUntilUtc;
                }
                else
                {
                    logger.LogWarning("Task {TaskName} lost its lease to another instance", Name);
                    await leaseCts.CancelAsync();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //the run has ended
            }
            catch (Exception exc)
            {
                logger.LogWarning(exc, "Could not renew the lease of task {TaskName}", Name);
                //stop while the lease still holds, not once it has run out: the task only notices
                //between units of work, and until then another instance could already be running it.
                //A renewal whose outcome is unknown counts as failed - stopping early is the safe side.
                //The next check comes one interval later at the earliest and later still when the timer
                //is late, so stop when it would come within two intervals of the end, not one
                if (DateTime.UtcNow.Add(_leaseRenewInterval * 2) >= leasedUntilUtc)
                    await leaseCts.CancelAsync();
            }
    }

    private static async Task<(IStoreContext storeContext, IWorkContext workContext)> InitializeContext(
        IServiceProvider serviceProvider, ScheduleTask scheduleTask)
    {
        var storeContextSetter = serviceProvider.GetRequiredService<IStoreContextSetter>();
        var storeContext = await storeContextSetter.InitializeStoreContext(scheduleTask.StoreId);

        var workContextSetter = serviceProvider.GetRequiredService<IWorkContextSetter>();
        var workContext = await workContextSetter.InitializeWorkContext(scheduleTask.StoreId);

        return (storeContext, workContext);
    }
}