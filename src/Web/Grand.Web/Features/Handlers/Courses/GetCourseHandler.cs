using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Courses;

public class GetCourseHandler : IRequestHandler<GetCourse, CourseModel>
{
    private readonly ICourseActionService _courseActionService;
    private readonly ICourseLessonService _courseLessonService;
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseSubjectService _courseSubjectService;

    private readonly MediaSettings _mediaSettings;
    private readonly IPictureService _pictureService;

    public GetCourseHandler(
        ICourseLevelService courseLevelService,
        ICourseSubjectService courseSubjectService,
        ICourseLessonService courseLessonService,
        ICourseActionService courseActionService,
        IPictureService pictureService,
        MediaSettings mediaSettings)
    {
        _courseLevelService = courseLevelService;
        _courseSubjectService = courseSubjectService;
        _courseLessonService = courseLessonService;
        _courseActionService = courseActionService;
        _pictureService = pictureService;
        _mediaSettings = mediaSettings;
    }

    public async Task<CourseModel> Handle(GetCourse request, CancellationToken cancellationToken)
    {
        var model = request.Course.ToModel(request.Language);
        model.Level = (await _courseLevelService.GetById(request.Course.LevelId))?.Name;

        if (!request.OutlineOnly)
            model.PictureUrl = await _pictureService.GetPictureUrl(request.Course.PictureId,
                _mediaSettings.CourseThumbPictureSize, false);
        //the name and the id break ties, so lessons with the same display order keep one order everywhere
        var subjects = (await _courseSubjectService.GetByCourseId(request.Course.Id))
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ThenBy(x => x.Id).ToList();
        foreach (var item in subjects)
            model.Subjects.Add(new CourseModel.Subject {
                Id = item.Id,
                Name = item.Name,
                DisplayOrder = item.DisplayOrder
            });

        //Lessons in reading order: by subject, then by their own order. A lesson whose subject was deleted comes last,
        //so it can still be opened and completed
        var subjectPosition = subjects.Select((subject, index) => (subject.Id, index))
            .ToDictionary(x => x.Id, x => x.index);
        var lessons = (await _courseLessonService.GetByCourseId(request.Course.Id))
            .Where(x => x.Published)
            .OrderBy(x => subjectPosition.GetValueOrDefault(x.SubjectId, int.MaxValue))
            .ThenBy(x => x.DisplayOrder)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Id);
        var completed = await _courseActionService.GetCompletedLessonIds(request.Customer.Id, request.Course.Id);
        foreach (var item in lessons)
            model.Lessons.Add(new CourseModel.Lesson {
                Id = item.Id,
                SubjectId = item.SubjectId,
                Name = item.Name,
                ShortDescription = item.ShortDescription,
                DisplayOrder = item.DisplayOrder,
                PictureUrl = request.OutlineOnly
                    ? null
                    : await _pictureService.GetPictureUrl(item.PictureId, _mediaSettings.LessonThumbPictureSize, false),
                Approved = completed.Contains(item.Id)
            });

        model.TotalLessons = model.Lessons.Count;
        model.CompletedLessons = model.Lessons.Count(x => x.Approved);
        model.Approved = model.TotalLessons > 0 && model.CompletedLessons == model.TotalLessons;
        model.ContinueLessonId = (model.Lessons.FirstOrDefault(x => !x.Approved) ?? model.Lessons.FirstOrDefault())?.Id;
        return model;
    }
}