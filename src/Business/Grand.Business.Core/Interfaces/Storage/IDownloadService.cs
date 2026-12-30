using Grand.Domain.Media;

namespace Grand.Business.Core.Interfaces.Storage;

/// <summary>
///     Download service interface
/// </summary>
public interface IDownloadService
{
    /// <summary>
    ///     Gets a download
    /// </summary>
    /// <param name="downloadId">Download identifier</param>
    /// <returns>Download</returns>
    Task<Download?> GetDownloadById(string? downloadId);

    /// <summary>
    ///     Gets a download, reading its stored file only when asked to
    /// </summary>
    /// <param name="downloadId">Download identifier</param>
    /// <param name="loadBinary">Whether DownloadBinary is filled from file storage</param>
    /// <returns>Download</returns>
    Task<Download?> GetDownloadById(string? downloadId, bool loadBinary);

    /// <summary>
    ///     Opens the stored file of a download for reading, without loading it into memory
    /// </summary>
    /// <param name="download">Download</param>
    /// <returns>The file, or null for a download kept as a URL or in the download record itself, or whose file is gone</returns>
    Task<Stream?> OpenDownloadStream(Download download);

    /// <summary>
    ///     Gets a download by GUID
    /// </summary>
    /// <param name="downloadGuid">Download GUID</param>
    /// <returns>Download</returns>
    Task<Download?> GetDownloadByGuid(Guid downloadGuid);

    /// <summary>
    ///     Inserts a download
    /// </summary>
    /// <param name="download">Download</param>
    Task InsertDownload(Download download);

    /// <summary>
    ///     Updates the download
    /// </summary>
    /// <param name="download">Download</param>
    Task UpdateDownload(Download download);

    /// <summary>
    ///     Deletes a download
    /// </summary>
    /// <param name="download">Download</param>
    Task DeleteDownload(Download download);

    /// <summary>
    ///     Deletes a download by identifier, without loading its file. Does nothing when it no longer exists
    /// </summary>
    /// <param name="downloadId">Download identifier</param>
    Task DeleteDownloadById(string? downloadId);
}