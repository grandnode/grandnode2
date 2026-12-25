using Grand.Domain;
using Grand.Domain.Messages;

namespace Grand.Business.Core.Interfaces.Messages;

public interface IQueuedEmailService
{
    /// <summary>
    ///     Inserts a queued email
    /// </summary>
    /// <param name="queuedEmail">Queued email</param>
    Task InsertQueuedEmail(QueuedEmail queuedEmail);

    /// <summary>
    ///     Updates a queued email
    /// </summary>
    /// <param name="queuedEmail">Queued email</param>
    Task UpdateQueuedEmail(QueuedEmail queuedEmail);

    /// <summary>
    ///     Updates what a try of sending a queued email changes: its tries, sent date and next try date
    /// </summary>
    /// <param name="queuedEmail">Queued email</param>
    Task UpdateSendTry(QueuedEmail queuedEmail);

    /// <summary>
    ///     Deleted a queued email and its invoice
    /// </summary>
    /// <param name="queuedEmail">Queued email</param>
    Task DeleteQueuedEmail(QueuedEmail queuedEmail);

    /// <summary>
    ///     Copies the invoice of a queued email, so that an email created from it owns a download of its own
    /// </summary>
    /// <param name="invoiceDownloadId">Download identifier of the invoice</param>
    /// <returns>Download identifier of the copy; null when there is no invoice to copy</returns>
    Task<string?> CopyInvoiceDownload(string? invoiceDownloadId);

    /// <summary>
    ///     Deleted a customer emails and their invoices
    /// </summary>
    /// <param name="email">email</param>
    Task DeleteCustomerEmail(string email);

    /// <summary>
    ///     Deleted the invoice emails of orders and their invoices
    /// </summary>
    /// <param name="orderIds">Order identifiers</param>
    Task DeleteOrderInvoiceEmails(IEnumerable<string> orderIds);

    /// <summary>
    ///     Gets a queued email by identifier
    /// </summary>
    /// <param name="queuedEmailId">Queued email identifier</param>
    /// <returns>Queued email</returns>
    Task<QueuedEmail?> GetQueuedEmailById(string? queuedEmailId);

    /// <summary>
    ///     Get queued emails by identifiers
    /// </summary>
    /// <param name="queuedEmailIds">queued email identifiers</param>
    /// <returns>Queued emails</returns>
    Task<IList<QueuedEmail>> GetQueuedEmailsByIds(string[] queuedEmailIds);

    /// <summary>
    ///     Search queued emails
    /// </summary>
    /// <param name="fromEmail">From Email</param>
    /// <param name="toEmail">To Email</param>
    /// <param name="text">Text</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <param name="loadNotSentItemsOnly">A value indicating whether to load only not sent emails</param>
    /// <param name="maxSendTries">Maximum send tries</param>
    /// <param name="loadOnlyItemsToBeSent">Load only items to be sent</param>
    /// <param name="loadNewest">A value indicating whether we should sort queued email descending; otherwise, ascending.</param>
    /// <param name="referenceId">Reference object</param>
    /// <param name="objectId">Object reference id</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Queued emails</returns>
    Task<IPagedList<QueuedEmail>> SearchEmails(string? fromEmail,
        string? toEmail, string? text, DateTime? createdFromUtc, DateTime? createdToUtc,
        bool loadNotSentItemsOnly, bool loadOnlyItemsToBeSent, int maxSendTries,
        bool loadNewest, int referenceId = -1, string? objectId = "",
        int pageIndex = 0, int pageSize = int.MaxValue);

    /// <summary>
    ///     Delete all queued emails and their invoices
    /// </summary>
    Task DeleteAllEmails();

    /// <summary>
    ///     Deletes the emails, and their invoices, sent before the date or created before it and given up after all
    ///     tries; an email still waiting to be sent is kept
    /// </summary>
    /// <param name="olderThanUtc">Date (UTC) before which an email was sent; a given-up email counts from its created date</param>
    /// <param name="maxSendTries">Tries after which the sending of an email is given up</param>
    Task DeleteSentOrFailedOlderThan(DateTime olderThanUtc, int maxSendTries);
}