using Grand.Domain.Courses;

namespace Grand.Business.Core.Interfaces.Marketing.Courses;

public interface ICourseLessonService
{
    Task<CourseLesson?> GetById(string? id);
    Task<IList<CourseLesson>> GetByCourseId(string courseId);

    /// <summary>
    ///     The published lessons of a course in reading order: by subject, then by their own display order. A lesson
    ///     whose subject was deleted comes last, so it can still be opened and completed
    /// </summary>
    Task<IList<CourseLesson>> GetPublishedInReadingOrder(string courseId);
    Task<CourseLesson> Update(CourseLesson courseLesson);
    Task<CourseLesson> Insert(CourseLesson courseLesson);
    Task Delete(CourseLesson courseLesson);
}