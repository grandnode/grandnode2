using Grand.Business.Core.Interfaces.Marketing.Contacts;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     Deletes personal data older than its retention period: sent or given-up queued e-mails and contact form
///     messages. A period of 0 keeps that data forever
/// </summary>
public class DataRetentionScheduleTask(
    IQueuedEmailService queuedEmailService,
    IContactUsService contactUsService,
    DataRetentionConfig dataRetentionConfig,
    QueuedEmailConfig queuedEmailConfig,
    ILogger<DataRetentionScheduleTask> logger) : IScheduleTask
{
    public async Task Execute(CancellationToken cancellationToken)
    {
        //a failure of one part must not keep the data of the other, but the run must still end as failed
        var errors = new List<Exception>();

        cancellationToken.ThrowIfCancellationRequested();
        if (GetCutoff(dataRetentionConfig.QueuedEmailDays) is { } queuedEmailCutoff)
            await Run(() => queuedEmailService.DeleteSentOrFailedOlderThan(queuedEmailCutoff,
                queuedEmailConfig.GetMaxSendTries()), "queued emails", errors, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        if (GetCutoff(dataRetentionConfig.ContactUsDays) is { } contactUsCutoff)
            await Run(() => contactUsService.DeleteOlderThan(contactUsCutoff), "contact form messages", errors,
                cancellationToken);

        if (errors.Count > 0)
            throw new AggregateException("Data retention: error deleting the personal data", errors);
    }

    /// <summary>
    ///     Gets the date before which the data is deleted; null keeps it forever - a period of 0 or less, or one longer
    ///     than the calendar reaches back
    /// </summary>
    private static DateTime? GetCutoff(int days)
    {
        var nowUtc = DateTime.UtcNow;
        if (days <= 0 || days >= (nowUtc - DateTime.MinValue).TotalDays)
            return null;

        return nowUtc.AddDays(-days);
    }

    private async Task Run(Func<Task> delete, string data, List<Exception> errors,
        CancellationToken cancellationToken)
    {
        try
        {
            await delete();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            //the runner logs the run as failed; this says which data was not deleted
            logger.LogError(ex, "Data retention: error deleting the {Data}", data);
            errors.Add(ex);
        }
    }
}
