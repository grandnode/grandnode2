using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Data;
using Grand.Domain.Courses;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Marketing.Events;

/// <summary>
///     Removes what belonged to a deleted course: its subjects, its lessons with their video and attachment files,
///     the progress of customers, and the link from the product that sold it
/// </summary>
public class CourseContentDeletedEventHandler : INotificationHandler<EntityDeleted<Course>>
{
    private readonly IRepository<CourseAction> _courseActionRepository;
    private readonly IRepository<CourseLesson> _courseLessonRepository;
    private readonly IRepository<CourseSubject> _courseSubjectRepository;
    private readonly IDownloadService _downloadService;
    private readonly IProductCourseService _productCourseService;

    public CourseContentDeletedEventHandler(
        IRepository<CourseSubject> courseSubjectRepository,
        IRepository<CourseLesson> courseLessonRepository,
        IRepository<CourseAction> courseActionRepository,
        IDownloadService downloadService,
        IProductCourseService productCourseService)
    {
        _courseSubjectRepository = courseSubjectRepository;
        _courseLessonRepository = courseLessonRepository;
        _courseActionRepository = courseActionRepository;
        _downloadService = downloadService;
        _productCourseService = productCourseService;
    }

    public async Task Handle(EntityDeleted<Course> notification, CancellationToken cancellationToken)
    {
        var courseId = notification.Entity.Id;

        var query = from l in _courseLessonRepository.Table
            where l.CourseId == courseId
            select l;
        var lessons = await _courseLessonRepository.ToListAsync(query);

        //records first, files last: a file storage failure leaves only files behind, not lessons of a missing course
        await _courseLessonRepository.DeleteManyAsync(x => x.CourseId == courseId);
        await _courseSubjectRepository.DeleteManyAsync(x => x.CourseId == courseId);
        await _courseActionRepository.DeleteManyAsync(x => x.CourseId == courseId);

        var product = await _productCourseService.GetProductByCourseId(courseId);
        if (product != null)
            await _productCourseService.UpdateCourseOnProduct(product.Id, string.Empty);

        foreach (var lesson in lessons)
        {
            await _downloadService.DeleteDownloadById(lesson.VideoFile);
            await _downloadService.DeleteDownloadById(lesson.AttachmentId);
        }
    }
}
