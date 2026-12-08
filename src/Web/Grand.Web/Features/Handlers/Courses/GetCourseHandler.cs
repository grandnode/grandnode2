using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Grand.Web.Services;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Courses;

public class GetCourseHandler : IRequestHandler<GetCourse, CourseModel>
{
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseOutlineService _courseOutlineService;
    private readonly MediaSettings _mediaSettings;
    private readonly IPictureService _pictureService;

    public GetCourseHandler(
        ICourseLevelService courseLevelService,
        ICourseOutlineService courseOutlineService,
        IPictureService pictureService,
        MediaSettings mediaSettings)
    {
        _courseLevelService = courseLevelService;
        _courseOutlineService = courseOutlineService;
        _pictureService = pictureService;
        _mediaSettings = mediaSettings;
    }

    public async Task<CourseModel> Handle(GetCourse request, CancellationToken cancellationToken)
    {
        var model = request.Course.ToModel(request.Language);
        model.Level = (await _courseLevelService.GetById(request.Course.LevelId))?.Name;
        model.PictureUrl = await _pictureService.GetPictureUrl(request.Course.PictureId,
            _mediaSettings.CourseThumbPictureSize, false);

        var outline = await _courseOutlineService.GetOutline(request.Course, request.Customer);
        foreach (var item in outline.Subjects)
            model.Subjects.Add(new CourseModel.Subject {
                Id = item.Id,
                Name = item.Name,
                DisplayOrder = item.DisplayOrder
            });
        foreach (var item in outline.Lessons)
            model.Lessons.Add(new CourseModel.Lesson {
                Id = item.Id,
                SubjectId = item.SubjectId,
                Name = item.Name,
                ShortDescription = item.ShortDescription,
                DisplayOrder = item.DisplayOrder,
                PictureUrl = await _pictureService.GetPictureUrl(item.PictureId, _mediaSettings.LessonThumbPictureSize,
                    false),
                Approved = outline.CompletedLessonIds.Contains(item.Id)
            });

        model.TotalLessons = outline.Lessons.Count;
        model.CompletedLessons = outline.CompletedCount;
        model.Approved = outline.Completed;
        model.ContinueLessonId = (model.Lessons.FirstOrDefault(x => !x.Approved) ?? model.Lessons.FirstOrDefault())?.Id;
        return model;
    }
}