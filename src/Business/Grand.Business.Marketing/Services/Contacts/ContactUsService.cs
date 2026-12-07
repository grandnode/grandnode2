using Grand.Business.Core.Interfaces.Marketing.Contacts;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Marketing.Services.Contacts;

/// <summary>
///     ContactUs interface
/// </summary>
public class ContactUsService : IContactUsService
{
    private const int DeleteBatchSize = 500;

    private readonly IRepository<ContactUs> _contactusRepository;
    private readonly IDownloadService _downloadService;
    private readonly ILogger<ContactUsService> _logger;
    private readonly IMediator _mediator;

    public ContactUsService(
        IRepository<ContactUs> contactusRepository,
        IMediator mediator,
        IDownloadService downloadService,
        ILogger<ContactUsService> logger)
    {
        _contactusRepository = contactusRepository;
        _mediator = mediator;
        _downloadService = downloadService;
        _logger = logger;
    }

    /// <summary>
    ///     Deletes a contactus item
    /// </summary>
    /// <param name="contactus">ContactUs item</param>
    public virtual async Task DeleteContactUs(ContactUs contactus)
    {
        ArgumentNullException.ThrowIfNull(contactus);

        await _contactusRepository.DeleteAsync(contactus);

        //event notification
        await _mediator.EntityDeleted(contactus);
    }

    /// <summary>
    ///     Clears table
    /// </summary>
    public virtual async Task ClearTable()
    {
        await _contactusRepository.ClearAsync();
    }

    /// <summary>
    ///     Deletes the contactus items created before the date, and the files uploaded with them
    /// </summary>
    /// <param name="createdBeforeUtc">Date (UTC) before which an item was created</param>
    public virtual async Task DeleteOlderThan(DateTime createdBeforeUtc)
    {
        //the files go first: once an item is gone, nothing leads to them, so an item whose file could not be
        //deleted is kept for a later try. The kept items come first in the identifier order, so the next batch
        //skips them
        var kept = 0;
        while (true)
        {
            var query = _contactusRepository.Table.Where(x => x.CreatedOnUtc < createdBeforeUtc)
                .OrderBy(x => x.Id).Skip(kept).Take(DeleteBatchSize)
                .Select(x => new ContactUs { Id = x.Id, Attributes = x.Attributes });
            var batch = await _contactusRepository.ToListAsync(query);

            var deletedIds = new List<string>();
            foreach (var contactus in batch)
                if (await DeleteUploadedFiles(contactus))
                    deletedIds.Add(contactus.Id);

            if (deletedIds.Count > 0)
                await _contactusRepository.DeleteManyAsync(x => deletedIds.Contains(x.Id));

            kept += batch.Count - deletedIds.Count;
            if (batch.Count < DeleteBatchSize)
                return;
        }
    }

    /// <summary>
    ///     Deletes the files uploaded with a contactus item through its file upload attributes
    /// </summary>
    /// <param name="contactus">ContactUs item</param>
    /// <returns>False when a file could not be deleted</returns>
    private async Task<bool> DeleteUploadedFiles(ContactUs contactus)
    {
        try
        {
            foreach (var attribute in contactus.Attributes)
            {
                if (!Guid.TryParse(attribute.Value, out var downloadGuid))
                    continue;

                //only the file uploaded for this attribute, not another download the value happens to name
                var download = await _downloadService.GetDownloadByGuid(downloadGuid);
                if (download is { DownloadType: DownloadType.ContactAttribute } && download.ReferenceId == attribute.Key)
                    await _downloadService.DeleteDownload(download);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting the files of the contact form message {ContactUsId}", contactus.Id);
            return false;
        }
    }

    /// <summary>
    ///     Gets all contactUs items
    /// </summary>
    /// <param name="fromUtc">ContactUs item creation from; null to load all records</param>
    /// <param name="toUtc">ContactUs item creation to; null to load all records</param>
    /// <param name="email">email</param>
    /// <param name="vendorId">vendorId; null to load all records</param>
    /// <param name="customerId">customerId; null to load all records</param>
    /// <param name="storeId">Store ident</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>ContactUs items</returns>
    public virtual async Task<IPagedList<ContactUs>> GetAllContactUs(DateTime? fromUtc = null, DateTime? toUtc = null,
        string? email = "", string vendorId = "", string customerId = "", string? storeId = "",
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var query = from c in _contactusRepository.Table
            select c;

        if (fromUtc.HasValue)
            query = query.Where(l => fromUtc.Value <= l.CreatedOnUtc);
        if (toUtc.HasValue)
            query = query.Where(l => toUtc.Value >= l.CreatedOnUtc);
        if (!string.IsNullOrEmpty(vendorId))
            query = query.Where(l => vendorId == l.VendorId);
        if (!string.IsNullOrEmpty(customerId))
            query = query.Where(l => customerId == l.CustomerId);
        if (!string.IsNullOrEmpty(storeId))
            query = query.Where(l => storeId == l.StoreId);

        if (!string.IsNullOrEmpty(email))
            query = query.Where(l => l.Email.ToLower().Contains(email.ToLower()));

        query = query.OrderByDescending(x => x.CreatedOnUtc);
        var contactus = await _contactusRepository.PagedAsync(query, pageIndex, pageSize);
        return contactus;
    }

    /// <summary>
    ///     Gets a contactus item
    /// </summary>
    /// <param name="contactUsId">ContactUs item identifier</param>
    /// <returns>ContactUs item</returns>
    public virtual Task<ContactUs?> GetContactUsById(string contactUsId)
    {
        return _contactusRepository.GetByIdAsync(contactUsId);
    }

    /// <summary>
    ///     Inserts a contactus item
    /// </summary>
    /// <param name="contactus">ContactUs</param>
    /// <returns>A contactus item</returns>
    public virtual async Task InsertContactUs(ContactUs contactus)
    {
        ArgumentNullException.ThrowIfNull(contactus);

        await _contactusRepository.InsertAsync(contactus);

        //event notification
        await _mediator.EntityInserted(contactus);
    }
}