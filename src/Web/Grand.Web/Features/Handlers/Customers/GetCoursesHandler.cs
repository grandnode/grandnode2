using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Models.Customer;
using Grand.Web.Services;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Customers;

public class GetCoursesHandler : IRequestHandler<GetCourses, CoursesModel>
{
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseOutlineService _courseOutlineService;
    private readonly ICourseService _courseService;
    private readonly MediaSettings _mediaSettings;
    private readonly IPictureService _pictureService;

    public GetCoursesHandler(ICourseService courseService,
        ICourseLevelService courseLevelService,
        ICourseOutlineService courseOutlineService,
        IPictureService pictureService,
        MediaSettings mediaSettings)
    {
        _courseService = courseService;
        _courseLevelService = courseLevelService;
        _courseOutlineService = courseOutlineService;
        _pictureService = pictureService;
        _mediaSettings = mediaSettings;
    }

    public async Task<CoursesModel> Handle(GetCourses request, CancellationToken cancellationToken)
    {
        var model = new CoursesModel {
            CustomerId = request.Customer.Id
        };
        var courses = await _courseService.GetByCustomer(request.Customer, request.Store.Id);
        foreach (var item in courses)
        {
            var course = item.ToModel(request.Language);
            var level = await _courseLevelService.GetById(item.LevelId);
            var outline = await _courseOutlineService.GetOutline(item, request.Customer);

            model.CourseList.Add(new CoursesModel.Course {
                Id = item.Id,
                Name = course.Name,
                SeName = course.SeName,
                ShortDescription = course.ShortDescription,
                Level = level?.Name,
                PictureUrl = await _pictureService.GetPictureUrl(item.PictureId,
                    _mediaSettings.CourseThumbPictureSize, false),
                TotalLessons = outline.Lessons.Count,
                CompletedLessons = outline.CompletedCount,
                Approved = outline.Completed
            });
        }

        return model;
    }
}