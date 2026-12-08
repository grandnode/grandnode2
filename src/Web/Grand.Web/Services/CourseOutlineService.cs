using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Domain.Courses;
using Grand.Domain.Customers;

namespace Grand.Web.Services;

public class CourseOutlineService(
    ICourseSubjectService courseSubjectService,
    ICourseLessonService courseLessonService,
    ICourseActionService courseActionService) : ICourseOutlineService
{
    public async Task<CourseOutline> GetOutline(Course course, Customer customer)
    {
        //the name and the id break ties, so lessons with the same display order keep one order everywhere
        var subjects = (await courseSubjectService.GetByCourseId(course.Id))
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ThenBy(x => x.Id).ToList();
        var subjectPosition = subjects.Select((subject, index) => (subject.Id, index))
            .ToDictionary(x => x.Id, x => x.index);

        //a lesson whose subject was deleted comes last, so it can still be opened and completed
        var lessons = (await courseLessonService.GetByCourseId(course.Id))
            .Where(x => x.Published)
            .OrderBy(x => subjectPosition.GetValueOrDefault(x.SubjectId, int.MaxValue))
            .ThenBy(x => x.DisplayOrder)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToList();

        var completed = await courseActionService.GetCompletedLessonIds(customer.Id, course.Id);
        return new CourseOutline(subjects, lessons, completed.ToHashSet());
    }
}
