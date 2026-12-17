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
