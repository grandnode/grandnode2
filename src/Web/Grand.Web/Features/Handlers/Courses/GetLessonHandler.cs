using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Courses;
using Grand.Web.Models.Course;
using Grand.Web.Services;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Courses;

public class GetLessonHandler : IRequestHandler<GetLesson, LessonModel>
{
    private readonly ICourseActionService _courseActionService;
    private readonly ICourseLevelService _courseLevelService;
    private readonly ICourseOutlineService _courseOutlineService;
    private readonly IPictureService _pictureService;

    public GetLessonHandler(
        ICourseLevelService courseLevelService,
        ICourseActionService courseActionService,
        ICourseOutlineService courseOutlineService,
        IPictureService pictureService)
    {
        _courseLevelService = courseLevelService;
        _courseActionService = courseActionService;
        _courseOutlineService = courseOutlineService;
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
                DisplayOrder = item.DisplayOrder,
                Approved = outline.CompletedLessonIds.Contains(item.Id)
            });
        model.LessonCount = outline.Lessons.Count;
        model.CompletedLessons = outline.CompletedCount;
        model.SubjectName = outline.Subjects.FirstOrDefault(x => x.Id == request.Lesson.SubjectId)?.Name;

        //an unpublished lesson, seen by a course manager, is not in the outline
        var position = model.Lessons.ToList().FindIndex(x => x.Id == request.Lesson.Id);
        if (position >= 0)
        {
            model.Approved = model.Lessons[position].Approved;
            model.LessonNumber = position + 1;
            model.PreviousLesson = position > 0 ? model.Lessons[position - 1] : null;
            model.NextLesson = position < model.Lessons.Count - 1 ? model.Lessons[position + 1] : null;
        }
        else
        {
            model.Approved = await _courseActionService.CustomerLessonCompleted(request.Customer.Id,
                request.Lesson.Id);
        }

        return model;
    }
}