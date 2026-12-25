using Grand.Domain.Courses;

namespace Grand.Web.Extensions;

public static class CourseExtensions
{
    /// <summary>
    ///     The published lessons in reading order: by subject, then by their own display order. A lesson whose subject
    ///     was deleted comes last, so it can still be opened and completed
    /// </summary>
    public static IList<CourseLesson> PublishedInReadingOrder(this IEnumerable<CourseLesson> lessons,
        IEnumerable<CourseSubject> subjects)
    {
        var subjectPosition = subjects.Select((subject, index) => (subject.Id, index))
            .ToDictionary(x => x.Id, x => x.index);

        return lessons.Where(x => x.Published)
            .OrderBy(x => subjectPosition.GetValueOrDefault(x.SubjectId, int.MaxValue))
            .ThenBy(x => x.DisplayOrder)
            .ToList();
    }
}
