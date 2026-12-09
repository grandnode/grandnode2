using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Courses;

public class GetLessonHandler : IRequestHandler<GetLesson, LessonModel>
{
    private readonly ICourseActionService _courseActionService;
    private readonly ICourseLessonService _courseLessonService;
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseSubjectService _courseSubjectService;
    private readonly IPictureService _pictureService;

    public GetLessonHandler(
        ICourseLevelService courseLevelService,
        ICourseSubjectService courseSubjectService,
        ICourseLessonService courseLessonService,
        ICourseActionService courseActionService,
        IPictureService pictureService)
    {
        _courseLevelService = courseLevelService;
        _courseSubjectService = courseSubjectService;
        _courseLessonService = courseLessonService;
        _courseActionService = courseActionService;
        _pictureService = pictureService;
    }

    public async Task<LessonModel> Handle(GetLesson request, CancellationToken cancellationToken)
    {
        var model = new LessonModel();

        var modelCourse = request.Course.ToModel(request.Language);
        model.Id = request.Lesson.Id;
        model.CourseId = modelCourse.Id;
        model.CourseDescription = modelCourse.Description;
        model.CourseName = modelCourse.Name;
        model.CourseSeName = modelCourse.SeName;
        model.MetaDescription = modelCourse.MetaDescription;
        model.MetaKeywords = modelCourse.MetaKeywords;
        model.MetaTitle = modelCourse.MetaTitle;
        model.Name = request.Lesson.Name;
        model.ShortDescription = request.Lesson.ShortDescription;
        model.Description = request.Lesson.Description;
        model.UserFields = request.Lesson.UserFields;
        model.CourseLevel = (await _courseLevelService.GetById(request.Course.LevelId))?.Name;

        //prepare picture
        model.PictureUrl = await _pictureService.GetPictureUrl(request.Lesson.PictureId, showDefaultPicture: false);

        if (!string.IsNullOrEmpty(request.Lesson.AttachmentId))
            model.DownloadFile = true;

        if (!string.IsNullOrEmpty(request.Lesson.VideoFile))
            model.VideoFile = true;

        //the course outline, and where this lesson sits in it
        var subjects = await _courseSubjectService.GetByCourseId(request.Course.Id);
        foreach (var item in subjects)
            model.Subjects.Add(new CourseModel.Subject {
                Id = item.Id,
                Name = item.Name,
                DisplayOrder = item.DisplayOrder
            });
        var completed = await _courseActionService.GetCompletedLessonIds(request.Customer.Id, request.Course.Id);
        foreach (var item in (await _courseLessonService.GetByCourseId(request.Course.Id)).PublishedInReadingOrder(subjects))
            model.Lessons.Add(new CourseModel.Lesson {
                Id = item.Id,
                SubjectId = item.SubjectId,
                Name = item.Name,
                DisplayOrder = item.DisplayOrder,
                Approved = completed.Contains(item.Id)
            });
        model.LessonCount = model.Lessons.Count;
        model.CompletedLessons = model.Lessons.Count(x => x.Approved);
        model.SubjectName = subjects.FirstOrDefault(x => x.Id == request.Lesson.SubjectId)?.Name;
        model.Approved = completed.Contains(request.Lesson.Id);

        //an unpublished lesson, seen by a course manager, is not in the outline
        var position = model.Lessons.ToList().FindIndex(x => x.Id == request.Lesson.Id);
        if (position >= 0)
        {
            model.LessonNumber = position + 1;
            model.PreviousLesson = position > 0 ? model.Lessons[position - 1] : null;
            model.NextLesson = position < model.Lessons.Count - 1 ? model.Lessons[position + 1] : null;
        }

        return model;
    }
}