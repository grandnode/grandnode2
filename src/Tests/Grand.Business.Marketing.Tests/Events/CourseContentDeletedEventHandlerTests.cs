using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Marketing.Events;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Courses;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Events;

[TestClass]
public class CourseContentDeletedEventHandlerTests
{
    private readonly MongoDBRepositoryTest<CourseAction> _actions = new();
    private readonly Mock<IDownloadService> _downloadService = new();
    private readonly MongoDBRepositoryTest<CourseLesson> _lessons = new();
    private readonly Mock<IProductCourseService> _productCourseService = new();
    private readonly MongoDBRepositoryTest<CourseSubject> _subjects = new();
    private readonly CourseContentDeletedEventHandler _handler;

    public CourseContentDeletedEventHandlerTests()
    {
        _handler = new CourseContentDeletedEventHandler(_subjects, _lessons, _actions, _downloadService.Object,
            _productCourseService.Object);
    }

    [TestMethod]
    public async Task Handle_RemovesSubjectsLessonsFilesAndProgressOfTheCourse_KeepsOthers()
    {
        await _subjects.InsertAsync(new CourseSubject { CourseId = "course1", Name = "a" });
        await _subjects.InsertAsync(new CourseSubject { CourseId = "other", Name = "b" });
        await _lessons.InsertAsync(new CourseLesson
            { CourseId = "course1", SubjectId = "s", Name = "l", VideoFile = "video1", AttachmentId = "file1" });
        await _lessons.InsertAsync(new CourseLesson { CourseId = "other", SubjectId = "s", Name = "l", VideoFile = "video2" });
        await _actions.InsertAsync(new CourseAction { CourseId = "course1", CustomerId = "c1", LessonId = "l" });
        await _actions.InsertAsync(new CourseAction { CourseId = "other", CustomerId = "c1", LessonId = "l" });

        await _handler.Handle(new EntityDeleted<Course>(new Course { Id = "course1" }), CancellationToken.None);

        Assert.AreEqual("other", _subjects.Table.Single().CourseId);
        Assert.AreEqual("other", _lessons.Table.Single().CourseId);
        Assert.AreEqual("other", _actions.Table.Single().CourseId);
        _downloadService.Verify(x => x.DeleteDownloadById("video1"), Times.Once);
        _downloadService.Verify(x => x.DeleteDownloadById("file1"), Times.Once);
        _downloadService.Verify(x => x.DeleteDownloadById("video2"), Times.Never);
    }

    [TestMethod]
    public async Task Handle_FileStorageFails_RecordsAlreadyRemoved()
    {
        await _subjects.InsertAsync(new CourseSubject { CourseId = "course1", Name = "a" });
        await _lessons.InsertAsync(new CourseLesson
            { CourseId = "course1", SubjectId = "s", Name = "l", VideoFile = "video1" });
        _downloadService.Setup(x => x.DeleteDownloadById("video1")).ThrowsAsync(new IOException());

        await Assert.ThrowsExactlyAsync<IOException>(() =>
            _handler.Handle(new EntityDeleted<Course>(new Course { Id = "course1" }), CancellationToken.None));

        Assert.IsEmpty(_lessons.Table);
        Assert.IsEmpty(_subjects.Table);
    }

    [TestMethod]
    public async Task Handle_ProductSoldTheCourse_LinkCleared()
    {
        _productCourseService.Setup(x => x.GetProductByCourseId("course1")).ReturnsAsync(new Product { Id = "p1" });

        await _handler.Handle(new EntityDeleted<Course>(new Course { Id = "course1" }), CancellationToken.None);

        _productCourseService.Verify(x => x.UpdateCourseOnProduct("p1", string.Empty), Times.Once);
    }
}
