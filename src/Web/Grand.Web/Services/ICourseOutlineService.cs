using Grand.Domain.Courses;
using Grand.Domain.Customers;

namespace Grand.Web.Services;

/// <summary>
///     The lessons of a course in reading order and the customer's progress in them, as the course page, the lesson
///     page and My courses show them
/// </summary>
public interface ICourseOutlineService
{
    /// <summary>
    ///     The subjects in their order and the published lessons by subject, then by their own order; a lesson whose
    ///     subject was deleted comes last
    /// </summary>
    Task<CourseOutline> GetOutline(Course course, Customer customer);
}

/// <summary>
///     A course's subjects, its published lessons in reading order, and the lessons the customer completed
/// </summary>
public record CourseOutline(
    IReadOnlyList<CourseSubject> Subjects,
    IReadOnlyList<CourseLesson> Lessons,
    IReadOnlySet<string> CompletedLessonIds)
{
    public int CompletedCount => Lessons.Count(x => CompletedLessonIds.Contains(x.Id));

    public bool Completed => Lessons.Count > 0 && CompletedCount == Lessons.Count;
}
