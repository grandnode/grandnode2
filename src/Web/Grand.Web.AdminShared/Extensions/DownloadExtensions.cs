using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;

namespace Grand.Web.AdminShared.Extensions;

public static class DownloadExtensions
{
    //a file uploaded for a record carries the record's download type and the record id as the reference
    public static bool IsAttachmentOf(this Download download, DownloadType downloadType, string referenceId) =>
        download != null && download.DownloadType == downloadType && download.ReferenceId == referenceId;

    /// <summary>
    ///     The id a record keeps in one of its download fields: the posted one when the record already holds it or the
    ///     file was uploaded for the record, otherwise the one it held
    /// </summary>
    public static async Task<string> OwnedDownloadId(this IDownloadService downloadService, string postedId,
        string storedId, DownloadType downloadType, string referenceId)
    {
        if (string.IsNullOrEmpty(postedId) || postedId == storedId) return postedId;

        var download = await downloadService.GetDownloadById(postedId);
        return download.IsAttachmentOf(downloadType, referenceId) ? postedId : storedId;
    }

    /// <summary>
    ///     Ties the file the form of a new record uploaded to that record and returns its id, or null when the posted
    ///     file is not such an upload. The form has no record id to send, so its upload carries the type, no reference
    ///     and the customer who uploaded it.
    /// </summary>
    public static async Task<string> ClaimNewRecordDownload(this IDownloadService downloadService, string postedId,
        DownloadType downloadType, string referenceId, string customerId)
    {
        if (string.IsNullOrEmpty(postedId)) return postedId;

        var download = await downloadService.GetDownloadById(postedId);
        if (download is not { ReferenceId: null or "" } || download.DownloadType != downloadType ||
            string.IsNullOrEmpty(customerId) || download.CustomerId != customerId)
            return null;

        download.ReferenceId = referenceId;
        //the binary is kept in file storage, not on the download
        download.DownloadBinary = null;
        await downloadService.UpdateDownload(download);
        return postedId;
    }

    /// <summary>
    ///     Deletes a file a record let go of, only when it belongs to that record
    /// </summary>
    public static async Task DeleteIfAttachmentOf(this IDownloadService downloadService, string downloadId,
        DownloadType downloadType, string referenceId)
    {
        if (string.IsNullOrEmpty(downloadId)) return;

        var download = await downloadService.GetDownloadById(downloadId);
        if (download.IsAttachmentOf(downloadType, referenceId))
            await downloadService.DeleteDownload(download);
    }
}
