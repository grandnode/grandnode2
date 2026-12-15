using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Tasks;
using Grand.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Common.Infrastructure;

/// <summary>
///     The result of a run: not claimed when another run of the task holds it, here or on another instance
/// </summary>
/// <param name="Claimed">Whether the run was claimed and executed</param>
/// <param name="Succeeded">Whether the task finished without an error</param>
/// <param name="Error">The task's error, when it failed</param>
public sealed record ScheduleTaskRunResult(bool Claimed, bool Succeeded, Exception? Error);

/// <summary>
///     Runs a schedule task as one claimed run, for the background loop and for "Run now" in the admin panel alike:
///     the claim keeps two runs of a task from overlapping on any instance, the lease is renewed while the task
///     executes, and only the run's result is written at the end
/// </summary>
public class ScheduleTaskRunner
{
    //unique per process - pod/machine names are not stable across scaling, so a random
    //id generated at startup is all that is needed to tell instances apart
    private static readonly string InstanceId = Guid.NewGuid().ToString("N");

    private readonly IServiceProvider _serviceProvider;
    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _leaseRenewInterval;

    public ScheduleTaskRunner(IServiceProvider serviceProvider)
        : this(serviceProvider, BackgroundServiceTask.LeaseRenewInterval, BackgroundServiceTask.LeaseDuration)
    {
    }

    internal ScheduleTaskRunner(IServiceProvider serviceProvider, TimeSpan leaseRenewInterval, TimeSpan leaseDuration)
    {
        _serviceProvider = serviceProvider;
        _leaseRenewInterval = leaseRenewInterval;
        _leaseDuration = leaseDuration;
    }

    /// <summary>
    ///     Claims the run of the task and executes it with the task's store and the background work customer
    /// </summary>
    /// <param name="serviceProvider">The scope the run uses</param>
    /// <param name="task">The task as read from the database just before</param>
    /// <param name="scheduleTask">The task's implementation</param>
    /// <param name="disableOnError">Whether a failed run disables the task</param>
    /// <param name="logger">Logger</param>
    /// <param name="stoppingToken">Cancelled when the application stops</param>
    public async Task<ScheduleTaskRunResult> Run(IServiceProvider serviceProvider, ScheduleTask task,
        IScheduleTask scheduleTask, bool disableOnError, ILogger logger, CancellationToken stoppingToken)
    {
        var scheduleTaskService = serviceProvider.GetRequiredService<IScheduleTaskService>();

        //claim this run atomically - when several instances race,
        //only one wins and executes the task (no duplicated e-mails etc.)
        var runStartUtc = DateTime.UtcNow;
        var claimed = await scheduleTaskService.TryClaimTaskRun(task.Id, task.LastStartUtc,
            runStartUtc, runStartUtc.Add(_leaseDuration), InstanceId);
        if (!claimed)
            return new ScheduleTaskRunResult(false, false, null);

        var succeeded = false;
        var stopped = false;
        Exception? error = null;

        //keeps other instances off the task while it runs, even past its next due time.
        //Its token is also the task's: cancelled on shutdown and when the lease is lost
        using var leaseCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var leaseRenewal = RenewLease(task, runStartUtc.Add(_leaseDuration), logger, leaseCts);
        try
        {
            //assign current customer (background task) / current store (from task).
            //Set in this frame, not in an awaited helper: AsyncLocal values written inside
            //an async method are discarded when it returns, so Execute would see null.
            //For the same reason the context of an admin request is back once the run returns
            var contextAccessor = serviceProvider.GetRequiredService<IContextAccessor>();
            var (storeContext, workContext) = await InitializeContext(serviceProvider, task);
            contextAccessor.StoreContext = storeContext;
            contextAccessor.WorkContext = workContext;

            logger.LogInformation("Task {TaskName} execute", task.ScheduleTaskName);
            await scheduleTask.Execute(leaseCts.Token);
            succeeded = true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            //application shutdown - not a task error. The run is still completed below, so its
            //lease is released and another instance need not wait for it to run out
            stopped = true;
            logger.LogInformation("Task {TaskName} stopped: the application is shutting down", task.ScheduleTaskName);
        }
        catch (OperationCanceledException exc) when (leaseCts.IsCancellationRequested)
        {
            //the lease was lost - another instance may run the task now, so this run stopped.
            //Not a task error, so it never disables the task
            stopped = true;
            logger.LogWarning(exc, "Task {TaskName} stopped: its lease was lost", task.ScheduleTaskName);
        }
        catch (Exception exc)
        {
            error = exc;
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
            !succeeded && !stopped && disableOnError);

        return new ScheduleTaskRunResult(true, succeeded, error);
    }

    /// <summary>
    /// Extends the lease of the claimed run until cancelled. Uses its own scope: it runs alongside
    /// the task, which keeps using the run's scope. A renewal that throws is only logged - the
    /// lease is several renewals long. The run is cancelled when another instance holds the lease,
    /// or when renewals kept failing and the next one would come too late: once the lease runs out
    /// another instance may claim the task, and the two must not run side by side.
    /// </summary>
    private async Task RenewLease(ScheduleTask task, DateTime leasedUntilUtc, ILogger logger,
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
                if (await scheduleTaskService.RenewTaskLease(task.Id, InstanceId, renewedUntilUtc))
                {
                    leasedUntilUtc = renewedUntilUtc;
                }
                else
                {
                    logger.LogWarning("Task {TaskName} lost its lease to another instance", task.ScheduleTaskName);
                    await leaseCts.CancelAsync();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //the run has ended
            }
            catch (Exception exc)
            {
                logger.LogWarning(exc, "Could not renew the lease of task {TaskName}", task.ScheduleTaskName);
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
