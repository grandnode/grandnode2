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
    private readonly IEmailAccountService _emailAccountService;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<QueuedMessagesSendScheduleTask> _logger;
    private readonly IQueuedEmailService _queuedEmailService;
    private readonly int _maxSendTries;
    private readonly int[] _retryDelayMinutes;


    public QueuedMessagesSendScheduleTask(IQueuedEmailService queuedEmailService,
        IEmailSender emailSender, ILogger<QueuedMessagesSendScheduleTask> logger,
        IEmailAccountService emailAccountService, QueuedEmailConfig queuedEmailConfig)
    {
        _queuedEmailService = queuedEmailService;
        _emailSender = emailSender;
        _logger = logger;
        _emailAccountService = emailAccountService;
        //the pause after each failed try, so the tries cover a few hours of an SMTP outage, not a few minutes
        _retryDelayMinutes = queuedEmailConfig.GetRetryDelayMinutes();
        //the same limit after which the retention task treats an e-mail as given up
        _maxSendTries = queuedEmailConfig.GetMaxSendTries();
    }

    /// <summary>
    ///     Executes a task
    /// </summary>
    public async Task Execute(CancellationToken cancellationToken)
    {
        var queuedEmails = await _queuedEmailService.SearchEmails(null, null, null, null, null, true, true, _maxSendTries,
            false, -1, null, 0, 500);
        //connecting and signing in takes longer than sending, so the run does it once for each account
        await using var connections = _emailSender.KeepConnectionsOpen();
        foreach (var queuedEmail in queuedEmails)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                //built inside the try: a message that cannot be read counts as a failed try, so it never
                //stops the run, and the e-mails after it, again and again. A list stored as null is empty
                var bcc = string.IsNullOrWhiteSpace(queuedEmail.Bcc)
                    ? null
                    : queuedEmail.Bcc.Split([';'], StringSplitOptions.RemoveEmptyEntries);
                var cc = string.IsNullOrWhiteSpace(queuedEmail.CC)
                    ? null
                    : queuedEmail.CC.Split([';'], StringSplitOptions.RemoveEmptyEntries);
                var attachedDownloads = queuedEmail.AttachedDownloads ?? [];
                if (!string.IsNullOrEmpty(queuedEmail.InvoiceDownloadId))
                    attachedDownloads = attachedDownloads.Append(queuedEmail.InvoiceDownloadId).ToList();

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
                    queuedEmail.AttachedFiles ?? [],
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
                _logger.LogError(exc, "Error sending the queued e-mail {QueuedEmailId}", queuedEmail.Id);
                //the last failed try has no pause - no try is left
                if (queuedEmail.SentTries >= 0 && queuedEmail.SentTries < _retryDelayMinutes.Length)
                    queuedEmail.DontSendBeforeDateUtc =
                        DateTime.UtcNow.AddMinutes(_retryDelayMinutes[queuedEmail.SentTries]);
            }

            queuedEmail.SentTries = queuedEmail.SentTries + 1;
            try
            {
                await _queuedEmailService.UpdateSendTry(queuedEmail);
            }
            catch (Exception exc)
            {
                //the run goes on with the next e-mails; a message sent now stays unsent in the queue, so it is
                //sent again on a later run
                _logger.LogError(exc,
                    "The send try of the queued e-mail {QueuedEmailId} could not be saved; a message sent now will be sent again",
                    queuedEmail.Id);
            }
        }
    }
}