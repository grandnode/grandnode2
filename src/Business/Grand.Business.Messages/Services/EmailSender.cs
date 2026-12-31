using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Messages;
using Grand.SharedKernel;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Grand.Business.Messages.Services;

/// <summary>
///     Email sender
/// </summary>
public class EmailSender : IEmailSender
{
    private readonly IDownloadService _downloadService;
    private readonly IMimeMappingService _mimeMappingService;

    public EmailSender(IDownloadService downloadService, IMimeMappingService mimeMappingService)
    {
        _downloadService = downloadService;
        _mimeMappingService = mimeMappingService;
    }

    /// <summary>
    ///     Sends an email
    /// </summary>
    /// <param name="emailAccount">Email account to use</param>
    /// <param name="subject">Subject</param>
    /// <param name="body">Body</param>
    /// <param name="fromAddress">From address</param>
    /// <param name="fromName">From display name</param>
    /// <param name="toAddress">To address</param>
    /// <param name="toName">To display name</param>
    /// <param name="replyToAddress">ReplyTo address</param>
    /// <param name="replyToName">ReplyTo display name</param>
    /// <param name="bccAddresses">BCC addresses list</param>
    /// <param name="ccAddresses">CC addresses list</param>
    /// <param name="attachmentFilePath">Attachment file path</param>
    /// <param name="attachmentFileName">
    ///     Attachment file name. If specified, then this file name will be sent to a recipient.
    ///     Otherwise, "AttachmentFilePath" name will be used.
    /// </param>
    /// <param name="attachedDownloads">Attachment download ID (another attachment)</param>
    /// <param name="attachedFiles">Files the email carries in itself</param>
    /// <param name="cancellationToken">
    ///     Aborts connecting to and authenticating with the SMTP server. Once the message is being sent it is
    ///     not cancelled: the server may already have accepted it
    /// </param>
    public virtual async Task SendEmail(EmailAccount emailAccount, string subject, string body,
        string fromAddress, string? fromName, string toAddress, string? toName,
        string? replyToAddress = null, string? replyToName = null,
        IEnumerable<string>? bccAddresses = null, IEnumerable<string>? ccAddresses = null,
        string? attachmentFilePath = null, string? attachmentFileName = null,
        IEnumerable<string>? attachedDownloads = null, IEnumerable<EmailAttachment>? attachedFiles = null,
        CancellationToken cancellationToken = default)

    {
        var message = new MimeMessage();
        //from, to, reply to
        message.From.Add(new MailboxAddress(fromName, fromAddress));
        message.To.Add(new MailboxAddress(toName, toAddress));
        if (!string.IsNullOrEmpty(replyToAddress)) message.ReplyTo.Add(new MailboxAddress(replyToName, replyToAddress));

        //BCC
        if (bccAddresses != null && bccAddresses.Any())
            foreach (var address in bccAddresses.Where(bccValue => !string.IsNullOrWhiteSpace(bccValue)))
                message.Bcc.Add(MailboxAddress.Parse(address.Trim()));

        //CC
        if (ccAddresses != null && ccAddresses.Any())
            foreach (var address in ccAddresses.Where(ccValue => !string.IsNullOrWhiteSpace(ccValue)))
                message.Cc.Add(MailboxAddress.Parse(address.Trim()));

        //subject
        message.Subject = subject;

        //content
        var builder = new BodyBuilder {
            HtmlBody = body
        };

        //create  the file attachment for this e-mail message
        if (!string.IsNullOrEmpty(attachmentFilePath) &&
            File.Exists(attachmentFilePath))
        {
            //the type comes from the name the attachment is given, else from the file's own
            var attachment = new MimePart(_mimeMappingService.Map(
                string.IsNullOrWhiteSpace(attachmentFileName) ? Path.GetFileName(attachmentFilePath) : attachmentFileName)) {
                Content = new MimeContent(File.OpenRead(attachmentFilePath)),
                ContentDisposition = new ContentDisposition(ContentDisposition.Attachment) {
                    CreationDate = File.GetCreationTime(attachmentFilePath),
                    ModificationDate = File.GetLastWriteTime(attachmentFilePath),
                    ReadDate = File.GetLastAccessTime(attachmentFilePath)
                },
                ContentTransferEncoding = ContentEncoding.Base64,
                FileName = Path.GetFileName(attachmentFilePath)
            };
            builder.Attachments.Add(attachment);
        }

        //another attachment?
        if (attachedDownloads != null)
            foreach (var attachedDownloadId in attachedDownloads)
            {
                var download = await _downloadService.GetDownloadById(attachedDownloadId);
                if (download?.DownloadBinary == null || download.UseDownloadUrl) continue;
                var fileName = !string.IsNullOrWhiteSpace(download.Filename) ? download.Filename : download.Id;
                fileName += download.Extension;
                var ms = new MemoryStream(download.DownloadBinary);
                var attachment = new MimePart(download.ContentType ?? _mimeMappingService.Map(fileName)) {
                    Content = new MimeContent(ms),
                    ContentDisposition = new ContentDisposition(ContentDisposition.Attachment) {
                        CreationDate = DateTime.UtcNow,
                        ModificationDate = DateTime.UtcNow,
                        ReadDate = DateTime.UtcNow
                    },
                    ContentTransferEncoding = ContentEncoding.Base64,
                    FileName = fileName
                };
                builder.Attachments.Add(attachment);
            }

        //files the email carries in itself; a stored content type that does not parse sends the file as binary
        if (attachedFiles != null)
            foreach (var file in attachedFiles)
                builder.Attachments.Add(file.FileName, file.Content,
                    ContentType.TryParse(file.ContentType, out var contentType)
                        ? contentType
                        : new ContentType("application", "octet-stream"));

        message.Body = builder.ToMessageBody();

        //send email
        using var smtpClient = new SmtpClient();
        //MailKit validates the server certificate by default; only an account with validation off replaces that check
        if (!emailAccount.UseServerCertificateValidation)
            smtpClient.ServerCertificateValidationCallback = (_, _, _, _) => true;
        await smtpClient.ConnectAsync(
            emailAccount.Host ?? throw new GrandException($"The email account {emailAccount.Id} has no host"),
            emailAccount.Port, (SecureSocketOptions)emailAccount.SecureSocketOptionsId, cancellationToken);
        await smtpClient.AuthenticateAsync(
            emailAccount.Username ?? throw new GrandException($"The email account {emailAccount.Id} has no user name"),
            emailAccount.Password ?? throw new GrandException($"The email account {emailAccount.Id} has no password"),
            cancellationToken);
        //not cancellable: the server may accept the message before its reply arrives, and a cancelled
        //send would then be reported as not sent - and the message sent again on the next try
        await smtpClient.SendAsync(message, CancellationToken.None);
        //not cancellable: the message is sent by now, and a cancelled QUIT would report it as not sent
        await smtpClient.DisconnectAsync(true, CancellationToken.None);
    }
}