using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Marketing.Services.Courses;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Courses;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Courses;

[TestClass]
public class CourseLessonServiceTests
{
    private CourseLessonService _courseLessonService;
    private Mock<IMediator> _mediatorMock;
    private IRepository<CourseLesson> _repository;
    private Mock<ICourseSubjectService> _subjectService;

    public CourseLessonServiceTests()
    {
        _repository = new MongoDBRepositoryTest<CourseLesson>();
        _mediatorMock = new Mock<IMediator>();
        _subjectService = new Mock<ICourseSubjectService>();
        _subjectService.Setup(x => x.GetByCourseId("course1")).ReturnsAsync(new List<CourseSubject> {
            new() { Id = "first", Name = "First", CourseId = "course1", DisplayOrder = 0 },
            new() { Id = "second", Name = "Second", CourseId = "course1", DisplayOrder = 1 }
        });
        _courseLessonService = new CourseLessonService(_repository, _subjectService.Object, _mediatorMock.Object);
    }

    [TestMethod]
    public async Task GetPublishedInReadingOrder_BySubjectThenOrder_OrphansLast_UnpublishedLeftOut()
    {
        foreach (var (id, subject, order, published) in new[] {
                     ("orphan", "deleted-subject", 0, true), ("second-1", "second", 1, true),
                     ("first-2", "first", 2, true), ("first-1", "first", 1, true), ("hidden", "first", 0, false)
                 })
            await _repository.InsertAsync(new CourseLesson {
                Id = id, Name = id, CourseId = "course1", SubjectId = subject, DisplayOrder = order,
                Published = published
            });
        await _repository.InsertAsync(new CourseLesson
            { Id = "other", Name = "other", CourseId = "course2", SubjectId = "first", Published = true });

        var result = await _courseLessonService.GetPublishedInReadingOrder("course1");

        CollectionAssert.AreEqual(new[] { "first-1", "first-2", "second-1", "orphan" },
            result.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task DeleteTest()
    {
        //Arrange
        var courseLesson = new CourseLesson {
            Name = "test"
        };
        await _courseLessonService.Insert(courseLesson);

        //Act
        await _courseLessonService.Delete(courseLesson);

        //Assert
        Assert.IsNull(_repository.Table.FirstOrDefault(x => x.Name == "test"));
        Assert.IsEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task GetByCourseIdTest()
    {
        //Arrange
        var courseLesson = new CourseLesson {
            Name = "test",
            CourseId = "1"
        };
        await _courseLessonService.Insert(courseLesson);

        //Act
        var result = await _courseLessonService.GetByCourseId(courseLesson.CourseId);

        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(1, result);
    }

    [TestMethod]
    public async Task GetByIdTest()
    {
        //Arrange
        var courseLesson = new CourseLesson {
            Name = "test"
        };
        await _courseLessonService.Insert(courseLesson);

        //Act
        var result = await _courseLessonService.GetById(courseLesson.Id);

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("test", result.Name);
    }

    [TestMethod]
    public async Task InsertTest()
    {
        //Act
        var courseLesson = new CourseLesson {
            Name = "test"
        };
        await _courseLessonService.Insert(courseLesson);

        //Assert
        Assert.IsNotEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task UpdateTest()
    {
        //Arrange
        var courseLesson = new CourseLesson {
            Name = "test"
        };
        await _courseLessonService.Insert(courseLesson);
        courseLesson.Name = "test2";

        //Act
        await _courseLessonService.Update(courseLesson);

        //Assert
        Assert.IsNotNull(_repository.Table.FirstOrDefault(x => x.Name == "test2"));
    }
}