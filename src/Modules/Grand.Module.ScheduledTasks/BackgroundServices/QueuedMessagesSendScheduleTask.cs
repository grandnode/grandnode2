using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Infrastructure.Configuration;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     Represents a task for sending queued message
/// </summary>
public class QueuedMessagesSendScheduleTask : IScheduleTask
{
    //the pause after each failed try, so the tries cover a few hours of an SMTP outage, not a few minutes
    private static readonly int[] DefaultRetryDelayMinutes = [1, 5, 15, 30, 60, 120];

    private readonly IEmailAccountService _emailAccountService;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<QueuedMessagesSendScheduleTask> _logger;
    private readonly IQueuedEmailService _queuedEmailService;
    private readonly int[] _retryDelayMinutes;


    public QueuedMessagesSendScheduleTask(IQueuedEmailService queuedEmailService,
        IEmailSender emailSender, ILogger<QueuedMessagesSendScheduleTask> logger,
        IEmailAccountService emailAccountService, QueuedEmailConfig queuedEmailConfig)
    {
        _queuedEmailService = queuedEmailService;
        _emailSender = emailSender;
        _logger = logger;
        _emailAccountService = emailAccountService;
        _retryDelayMinutes = queuedEmailConfig.RetryDelayMinutes is { Length: > 0 } retryDelayMinutes
            ? retryDelayMinutes
            : DefaultRetryDelayMinutes;
    }

    /// <summary>
    ///     Executes a task
    /// </summary>
    public async Task Execute(CancellationToken cancellationToken)
    {
        //one try more than there are pauses between tries
        var maxTries = _retryDelayMinutes.Length + 1;
        var queuedEmails = await _queuedEmailService.SearchEmails(null, null, null, null, null, true, true, maxTries,
            false, -1, null, 0, 500);
        foreach (var queuedEmail in queuedEmails)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var bcc = string.IsNullOrWhiteSpace(queuedEmail.Bcc)
                ? null
                : queuedEmail.Bcc.Split([';'], StringSplitOptions.RemoveEmptyEntries);
            var cc = string.IsNullOrWhiteSpace(queuedEmail.CC)
                ? null
                : queuedEmail.CC.Split([';'], StringSplitOptions.RemoveEmptyEntries);
            var attachedDownloads = string.IsNullOrEmpty(queuedEmail.InvoiceDownloadId)
                ? queuedEmail.AttachedDownloads
                : queuedEmail.AttachedDownloads.Append(queuedEmail.InvoiceDownloadId);

            try
            {
                //a message that cannot be sent counts as a failed try, as any other sending error
                var emailAccount = await _emailAccountService.GetEmailAccountById(queuedEmail.EmailAccountId) ??
                                   throw new GrandException("The email account of the message does not exist");
                await _emailSender.SendEmail(emailAccount,
                    queuedEmail.Subject ?? "",
                    queuedEmail.Body ?? "",
                    queuedEmail.From ?? throw new GrandException("The message has no sender address"),
                    queuedEmail.FromName,
                    queuedEmail.To ?? throw new GrandException("The message has no recipient address"),
                    queuedEmail.ToName,
                    queuedEmail.ReplyTo,
                    queuedEmail.ReplyToName,
                    bcc,
                    cc,
                    queuedEmail.AttachmentFilePath,
                    queuedEmail.AttachmentFileName,
                    attachedDownloads,
                    queuedEmail.AttachedFiles,
                    cancellationToken);

                queuedEmail.SentOnUtc = DateTime.UtcNow;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //the run was stopped mid-send - the e-mail stays queued for the next run
                //and the interrupted attempt does not count as a try
                throw;
            }
            catch (Exception exc)
            {
                _logger.LogError(exc, "Error sending e-mail. {ExcMessage}", exc.Message);
                //the last failed try has no pause - no try is left
                if (queuedEmail.SentTries >= 0 && queuedEmail.SentTries < _retryDelayMinutes.Length)
                    queuedEmail.DontSendBeforeDateUtc =
                        DateTime.UtcNow.AddMinutes(_retryDelayMinutes[queuedEmail.SentTries]);
            }

            queuedEmail.SentTries = queuedEmail.SentTries + 1;
            await _queuedEmailService.UpdateQueuedEmail(queuedEmail);
        }
    }
}