using Grand.Data.Mongo;
using MongoDB.Bson;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Data.Tests.MongoDb;

[TestClass]
public class MongoStoreFilesContextTests
{
    private readonly MongoStoreFilesContext _context = new(
        DriverTestConfiguration.Client.GetDatabase(DriverTestConfiguration.DatabaseNamespace.DatabaseName));

    [TestMethod]
    public async Task BucketDelete_RemovesTheFile()
    {
        var id = await _context.BucketUploadFromBytes("file.bin", [1, 2, 3]);

        await _context.BucketDelete(id);

        await Assert.ThrowsExactlyAsync<MongoDB.Driver.GridFS.GridFSFileNotFoundException>(() =>
            _context.BucketDownload(id));
    }

    [TestMethod]
    public async Task BucketDelete_FileAlreadyGone_NoException()
    {
        //a download record can outlive its file; deleting the record must still work
        await _context.BucketDelete(ObjectId.GenerateNewId().ToString());
    }
}
