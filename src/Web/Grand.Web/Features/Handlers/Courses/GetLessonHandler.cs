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
    private readonly IMediator _mediator;
    private readonly IPictureService _pictureService;

    public GetLessonHandler(
        ICourseActionService courseActionService,
        IPictureService pictureService,
        IMediator mediator)
    {
        _courseActionService = courseActionService;
        _pictureService = pictureService;
        _mediator = mediator;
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

        //prepare picture
        model.PictureUrl = await _pictureService.GetPictureUrl(request.Lesson.PictureId, showDefaultPicture: false);

        if (!string.IsNullOrEmpty(request.Lesson.AttachmentId))
            model.DownloadFile = true;

        if (!string.IsNullOrEmpty(request.Lesson.VideoFile))
            model.VideoFile = true;

        //the course outline, and where this lesson sits in it
        var course = await _mediator.Send(new GetCourse {
            Course = request.Course,
            Customer = request.Customer,
            Language = request.Language,
            OutlineOnly = true
        }, cancellationToken);
        model.CourseLevel = course.Level;
        model.Subjects = course.Subjects;
        model.Lessons = course.Lessons;
        model.LessonCount = course.TotalLessons;
        model.CompletedLessons = course.CompletedLessons;
        model.SubjectName = course.Subjects.FirstOrDefault(x => x.Id == request.Lesson.SubjectId)?.Name;

        //an unpublished lesson, seen by a course manager, is not in the outline
        var lessons = course.Lessons.ToList();
        var position = lessons.FindIndex(x => x.Id == request.Lesson.Id);
        if (position >= 0)
        {
            model.Approved = lessons[position].Approved;
            model.LessonNumber = position + 1;
            model.PreviousLesson = position > 0 ? lessons[position - 1] : null;
            model.NextLesson = position < lessons.Count - 1 ? lessons[position + 1] : null;
        }
        else
        {
            model.Approved = await _courseActionService.CustomerLessonCompleted(request.Customer.Id,
                request.Lesson.Id);
        }

        return model;
    }
}