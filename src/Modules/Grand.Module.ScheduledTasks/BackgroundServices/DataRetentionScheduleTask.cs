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
        cancellationToken.ThrowIfCancellationRequested();
        if (dataRetentionConfig.QueuedEmailDays > 0)
            try
            {
                await queuedEmailService.DeleteSentOrFailedOlderThan(
                    DateTime.UtcNow.AddDays(-dataRetentionConfig.QueuedEmailDays), queuedEmailConfig.GetMaxSendTries());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                //a failure here must not keep the contact form messages
                logger.LogError(ex, "Data retention: error deleting the queued emails");
            }

        cancellationToken.ThrowIfCancellationRequested();
        if (dataRetentionConfig.ContactUsDays > 0)
            try
            {
                await contactUsService.DeleteOlderThan(DateTime.UtcNow.AddDays(-dataRetentionConfig.ContactUsDays));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Data retention: error deleting the contact form messages");
            }
    }
}
