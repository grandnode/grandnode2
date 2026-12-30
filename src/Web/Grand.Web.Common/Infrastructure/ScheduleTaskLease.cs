using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Common.Infrastructure;

/// <summary>
/// The lease of a claimed schedule task run, shared by the background runner and Run now in the admin,
/// so that a run started either way keeps every other run of the task off until it ends.
/// </summary>
public static class ScheduleTaskLease
{
    //how long a claimed run blocks other instances; the running instance renews it while the
    //task executes, so it only runs out when that instance dies without finishing the run
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RenewInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Extends the lease of the claimed run until cancelled. Uses its own scope: it runs alongside
    /// the task, which keeps using the caller's scope. A renewal that throws is only logged - the
    /// lease is several renewals long. The run is cancelled when another instance holds the lease,
    /// or when renewals kept failing and the next one would come too late: once the lease runs out
    /// another instance may claim the task, and the two must not run side by side.
    /// </summary>
    /// <param name="scopeFactory">Creates the scope each renewal runs in</param>
    /// <param name="taskId">Task identifier</param>
    /// <param name="taskName">Task name, for the log</param>
    /// <param name="instanceId">Identifier the run was claimed with</param>
    /// <param name="leasedUntilUtc">End of the lease taken by the claim</param>
    /// <param name="leaseDuration">Length of each renewed lease</param>
    /// <param name="renewInterval">Time between renewals</param>
    /// <param name="logger">Logger</param>
    /// <param name="leaseCts">Cancelled by the caller when the run ends, and here when the lease is lost</param>
    public static async Task Renew(IServiceScopeFactory scopeFactory, string taskId, string? taskName,
        string instanceId, DateTime leasedUntilUtc, TimeSpan leaseDuration, TimeSpan renewInterval, ILogger logger,
        CancellationTokenSource leaseCts)
    {
        var cancellationToken = leaseCts.Token;
        while (!cancellationToken.IsCancellationRequested)
            try
            {
                await Task.Delay(renewInterval, cancellationToken);

                using var scope = scopeFactory.CreateScope();
                var scheduleTaskService = scope.ServiceProvider.GetRequiredService<IScheduleTaskService>();
                var renewedUntilUtc = DateTime.UtcNow.Add(leaseDuration);
                if (await scheduleTaskService.RenewTaskLease(taskId, instanceId, renewedUntilUtc))
                {
                    leasedUntilUtc = renewedUntilUtc;
                }
                else
                {
                    logger.LogWarning("Task {TaskName} lost its lease to another instance", taskName);
                    await leaseCts.CancelAsync();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //the run has ended
            }
            catch (Exception exc)
            {
                logger.LogWarning(exc, "Could not renew the lease of task {TaskName}", taskName);
                //stop while the lease still holds, not once it has run out: the task only notices
                //between units of work, and until then another instance could already be running it.
                //A renewal whose outcome is unknown counts as failed - stopping early is the safe side.
                //The next check comes one interval later at the earliest and later still when the timer
                //is late, so stop when it would come within two intervals of the end, not one
                if (DateTime.UtcNow.Add(renewInterval * 2) >= leasedUntilUtc)
                    await leaseCts.CancelAsync();
            }
    }
}
