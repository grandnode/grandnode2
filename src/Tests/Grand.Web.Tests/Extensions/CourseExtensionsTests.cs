using Grand.Domain.Courses;
using Grand.Web.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Tests.Extensions;

[TestClass]
public class CourseExtensionsTests
{
    private static readonly CourseSubject[] Subjects = [
        new() { Id = "first", Name = "First", CourseId = "course1" },
        new() { Id = "second", Name = "Second", CourseId = "course1" }
    ];

    private static CourseLesson Lesson(string id, string subjectId, int displayOrder, bool published = true)
    {
        return new CourseLesson {
            Id = id, Name = id, CourseId = "course1", SubjectId = subjectId, DisplayOrder = displayOrder,
            Published = published
        };
    }

    [TestMethod]
    public void PublishedInReadingOrder_BySubjectThenOrder_OrphansLast_UnpublishedLeftOut()
    {
        var lessons = new[] {
            Lesson("orphan", "deleted-subject", 0), Lesson("second-1", "second", 1), Lesson("first-2", "first", 2),
            Lesson("first-1", "first", 1), Lesson("hidden", "first", 0, false)
        };

        var result = lessons.PublishedInReadingOrder(Subjects);

        CollectionAssert.AreEqual(new[] { "first-1", "first-2", "second-1", "orphan" },
            result.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public void PublishedInReadingOrder_DisplayOrderRestartsPerSubject_SubjectsStayTogether()
    {
        var lessons = new[] { Lesson("second-1", "second", 1), Lesson("first-2", "first", 2), Lesson("first-1", "first", 1) };

        var result = lessons.PublishedInReadingOrder(Subjects);

        CollectionAssert.AreEqual(new[] { "first-1", "first-2", "second-1" }, result.Select(x => x.Id).ToList());
    }
}
