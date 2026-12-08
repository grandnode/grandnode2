using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Models.Customer;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Customers;

public class GetCoursesHandler : IRequestHandler<GetCourses, CoursesModel>
{
    private readonly ICourseActionService _courseActionService;
    private readonly ICourseLessonService _courseLessonService;
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseService _courseService;
    private readonly MediaSettings _mediaSettings;
    private readonly IPictureService _pictureService;

    public GetCoursesHandler(ICourseService courseService,
        ICourseLevelService courseLevelService,
        ICourseLessonService courseLessonService,
        ICourseActionService courseActionService,
        IPictureService pictureService,
        MediaSettings mediaSettings)
    {
        _courseService = courseService;
        _courseLevelService = courseLevelService;
        _courseLessonService = courseLessonService;
        _courseActionService = courseActionService;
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
            var lessonIds = (await _courseLessonService.GetByCourseId(item.Id))
                .Where(x => x.Published).Select(x => x.Id).ToList();
            var completed = await _courseActionService.GetCompletedLessonIds(request.Customer.Id, item.Id);
            var completedCount = lessonIds.Count(completed.Contains);

            model.CourseList.Add(new CoursesModel.Course {
                Id = item.Id,
                Name = course.Name,
                SeName = course.SeName,
                ShortDescription = course.ShortDescription,
                Level = level?.Name,
                PictureUrl = await _pictureService.GetPictureUrl(item.PictureId,
                    _mediaSettings.CourseThumbPictureSize, false),
                TotalLessons = lessonIds.Count,
                CompletedLessons = completedCount,
                Approved = lessonIds.Count > 0 && completedCount == lessonIds.Count
            });
        }

        return model;
    }
}