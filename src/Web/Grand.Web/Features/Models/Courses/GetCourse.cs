using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Web.Models.Course;
using Grand.Mediator;

namespace Grand.Web.Features.Models.Courses;

public class GetCourse : IRequest<CourseModel>
{
    public required Customer Customer { get; set; }
    public required Language Language { get; set; }
    public required Course Course { get; set; }

    /// <summary>
    ///     Leaves the pictures out, for a page that lists the lessons by name only
    /// </summary>
    public bool OutlineOnly { get; set; }
}