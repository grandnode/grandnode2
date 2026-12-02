using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     Represents a task for sending queued message
/// </summary>
public class QueuedMessagesSendScheduleTask : IScheduleTask
{
    //the pause after each failed try, so the tries cover a few hours of an SMTP outage, not a few minutes
    private static readonly TimeSpan[] RetryDelays = [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)
    ];

    private static readonly int MaxTries = RetryDelays.Length + 1;

    private readonly IEmailAccountService _emailAccountService;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<QueuedMessagesSendScheduleTask> _logger;
    private readonly IQueuedEmailService _queuedEmailService;


    public QueuedMessagesSendScheduleTask(IQueuedEmailService queuedEmailService,
        IEmailSender emailSender, ILogger<QueuedMessagesSendScheduleTask> logger,
        IEmailAccountService emailAccountService)
    {
        _queuedEmailService = queuedEmailService;
        _emailSender = emailSender;
        _logger = logger;
        _emailAccountService = emailAccountService;
    }

    /// <summary>
    ///     Executes a task
    /// </summary>
    public async Task Execute(CancellationToken cancellationToken)
    {
        var queuedEmails = await _queuedEmailService.SearchEmails(null, null, null, null, null, true, true, MaxTries,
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
                if (queuedEmail.SentTries + 1 < MaxTries)
                    queuedEmail.DontSendBeforeDateUtc = DateTime.UtcNow.Add(RetryDelays[queuedEmail.SentTries]);
            }

            queuedEmail.SentTries = queuedEmail.SentTries + 1;
            await _queuedEmailService.UpdateQueuedEmail(queuedEmail);
        }
    }
}