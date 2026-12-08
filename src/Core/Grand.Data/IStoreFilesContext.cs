namespace Grand.Data;

public interface IStoreFilesContext
{
    Task<byte[]> BucketDownload(string id);
    Task<Stream?> BucketOpenDownloadStream(string id);
    Task BucketDelete(string id);
    Task<string> BucketUploadFromBytes(string filename, byte[] source);
}