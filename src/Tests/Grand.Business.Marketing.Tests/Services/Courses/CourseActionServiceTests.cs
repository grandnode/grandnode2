using Grand.Business.Marketing.Services.Courses;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Courses;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Courses;

[TestClass]
public class CourseActionServiceTests
{
    private Mock<IRepository<CourseAction>> _courseActionRepository;
    private CourseActionService _courseActionService;
    private Mock<IMediator> _mediatorMock;

    public CourseActionServiceTests()
    {
        _courseActionRepository = new Mock<IRepository<CourseAction>>();
        _mediatorMock = new Mock<IMediator>();
        _courseActionService = new CourseActionService(_courseActionRepository.Object, _mediatorMock.Object);
    }

    [TestMethod]
    public void InsertAsync_NullArgument_ThrowExcepiton()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _courseActionService.InsertAsync(null!),
            "courseAction");
    }

    [TestMethod]
    public async Task InsertAsync_NullArgument_InvokeRepository()
    {
        await _courseActionService.InsertAsync(new CourseAction());
        _courseActionRepository.Verify(c => c.InsertAsync(It.IsAny<CourseAction>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<CourseAction>>(), default), Times.Once);
    }

    [TestMethod]
    public void Update_NullArgument_ThrowExcepiton()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _courseActionService.Update(null!),
            "courseAction");
    }


    [TestMethod]
    public async Task GetCompletedLessonIds_FinishedLessonsOfCustomerAndCourse()
    {
        var repository = new MongoDBRepositoryTest<CourseAction>();
        await repository.InsertAsync(new CourseAction
            { CustomerId = "c1", CourseId = "course1", LessonId = "l1", Finished = true });
        await repository.InsertAsync(new CourseAction
            { CustomerId = "c1", CourseId = "course1", LessonId = "l2", Finished = false });
        await repository.InsertAsync(new CourseAction
            { CustomerId = "c2", CourseId = "course1", LessonId = "l3", Finished = true });
        await repository.InsertAsync(new CourseAction
            { CustomerId = "c1", CourseId = "course2", LessonId = "l4", Finished = true });
        var service = new CourseActionService(repository, _mediatorMock.Object);

        var result = await service.GetCompletedLessonIds("c1", "course1");

        CollectionAssert.AreEquivalent(new[] { "l1" }, result.ToList());
    }

    [TestMethod]
    public async Task Update_ValidArgument_InvokeRepository()
    {
        await _courseActionService.Update(new CourseAction());
        _courseActionRepository.Verify(c => c.UpdateAsync(It.IsAny<CourseAction>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<CourseAction>>(), default), Times.Once);
    }
}