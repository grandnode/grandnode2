using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Courses;
using Grand.Web.AdminShared.Extensions;
using Grand.Web.AdminShared.Extensions.Mapping;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Models.Courses;
using Grand.Web.Common.Extensions;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Grand.Web.AdminShared.Services;

public class CourseViewModelService(
    ICourseService courseService,
    ICourseLevelService courseLevelService,
    ICourseLessonService courseLessonService,
    ICourseSubjectService courseSubjectService,
    IPictureService pictureService,
    ITranslationService translationService,
    IProductCourseService productCourseService,
    IDownloadService downloadService,
    IProductService productService,
    IStoreService storeService,
    IVendorService vendorService,
    ISeNameService seNameService,
    IEnumTranslationService enumTranslationService)
    : ICourseViewModelService
{
    public virtual async Task<CourseModel> PrepareCourseModel(CourseModel model = null)
    {
        model ??= new CourseModel {
            Published = true
        };

        foreach (var item in await courseLevelService.GetAll())
            model.AvailableLevels.Add(new SelectListItem {
                Text = item.Name,
                Value = item.Id
            });
        if (!string.IsNullOrEmpty(model.ProductId))
            model.ProductName = (await productService.GetProductById(model.ProductId))?.Name;
        return model;
    }

    public virtual async Task<Course> InsertCourseModel(CourseModel model)
    {
        var course = model.ToEntity();
        //a picture is uploaded once the record is saved, so a new record never points at an existing one
        course.PictureId = "";

        //locales
        course.Locales = await seNameService.TranslationSeNameProperties(model.Locales, course, x => x.Name);
        course.SeName = await seNameService.ValidateSeName(course, model.SeName, course.Name, true);
        
        await courseService.Insert(course);
        await seNameService.SaveSeName(course);

        //course on the product 
        if (!string.IsNullOrEmpty(course.ProductId))
            await productCourseService.UpdateCourseOnProduct(course.ProductId, course.Id);

        return course;
    }

    public virtual async Task<Course> UpdateCourseModel(Course course, CourseModel model)
    {
        var prevPictureId = course.PictureId;
        var prevProductId = course.ProductId;

        course = model.ToEntity(course);
        course.PictureId = await pictureService.AcceptPictureId(course.PictureId, prevPictureId, Reference.Course, course.Id);
        
        //locales
        course.Locales = await seNameService.TranslationSeNameProperties(model.Locales, course, x => x.Name);
        course.SeName = await seNameService.ValidateSeName(course, model.SeName, course.Name, true);

        await courseService.Update(course);
        
        //search engine name
        await seNameService.SaveSeName(course);

        //delete an old picture (if deleted or updated)
        await pictureService.DeleteReplacedPicture(prevPictureId, course.PictureId, Reference.Course, course.Id);

        //update picture seo file name
        await pictureService.UpdatePictureSeoName(course.PictureId, Reference.Course, course.Id, course.Name);

        //course on the product 
        if (!string.IsNullOrEmpty(prevProductId))
            await productCourseService.UpdateCourseOnProduct(prevProductId, string.Empty);

        if (!string.IsNullOrEmpty(course.ProductId))
            await productCourseService.UpdateCourseOnProduct(course.ProductId, course.Id);

        return course;
    }

    public virtual async Task DeleteCourse(Course course)
    {
        await courseService.Delete(course);
    }

    public virtual async Task<CourseLessonModel> PrepareCourseLessonModel(string courseId,
        CourseLessonModel model = null)
    {
        model ??= new CourseLessonModel {
            Published = true
        };
        model.CourseId = courseId;

        foreach (var item in await courseSubjectService.GetByCourseId(courseId))
            model.AvailableSubjects.Add(new SelectListItem {
                Text = item.Name,
                Value = item.Id
            });

        return model;
    }

    public virtual async Task<CourseLesson> InsertCourseLessonModel(CourseLessonModel model)
    {
        var lesson = model.ToEntity();
        //a lesson's picture is uploaded for its course
        lesson.PictureId = await pictureService.AcceptPictureId(lesson.PictureId, null, Reference.Course, lesson.CourseId);
        await courseLessonService.Insert(lesson);

        return lesson;
    }

    public virtual async Task<CourseLesson> UpdateCourseLessonModel(CourseLesson lesson, CourseLessonModel model)
    {
        var prevAttachmentId = lesson.AttachmentId;
        var prevVideoFile = lesson.VideoFile;

        var prevPictureId = lesson.PictureId;
        var courseId = lesson.CourseId;
        lesson = model.ToEntity(lesson);
        lesson.PictureId = await pictureService.AcceptPictureId(lesson.PictureId, prevPictureId, Reference.Course, courseId);
        await courseLessonService.Update(lesson);

        //delete an old picture (if deleted or updated)
        await pictureService.DeleteReplacedPicture(prevPictureId, lesson.PictureId, Reference.Course, courseId);

        //delete an old "attachment" file (if deleted or updated)
        if (!string.IsNullOrEmpty(prevAttachmentId) && prevAttachmentId != lesson.AttachmentId)
        {
            var prevAttachment = await downloadService.GetDownloadById(prevAttachmentId);
            if (prevAttachment != null)
                await downloadService.DeleteDownload(prevAttachment);
        }

        //delete an old "video" file (if deleted or updated)
        if (!string.IsNullOrEmpty(prevVideoFile) && prevVideoFile != lesson.VideoFile)
        {
            var prevVideo = await downloadService.GetDownloadById(prevVideoFile);
            if (prevVideo != null)
                await downloadService.DeleteDownload(prevVideo);
        }

        return lesson;
    }

    public virtual async Task DeleteCourseLesson(CourseLesson lesson)
    {
        await courseLessonService.Delete(lesson);

        if (!string.IsNullOrEmpty(lesson.VideoFile))
        {
            var prevVideo = await downloadService.GetDownloadById(lesson.VideoFile);
            if (prevVideo != null)
                await downloadService.DeleteDownload(prevVideo);
        }

        if (!string.IsNullOrEmpty(lesson.AttachmentId))
        {
            var prevAttachment = await downloadService.GetDownloadById(lesson.AttachmentId);
            if (prevAttachment != null)
                await downloadService.DeleteDownload(prevAttachment);
        }
    }

    public virtual async Task<CourseModel.AssociateProductToCourseModel> PrepareAssociateProductToCourseModel()
    {
        var model = new CourseModel.AssociateProductToCourseModel();
        //stores
        model.AvailableStores.Add(new SelectListItem
            { Text = translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var s in await storeService.GetAllStores())
            model.AvailableStores.Add(new SelectListItem { Text = s.Shortcut, Value = s.Id });

        //vendors
        model.AvailableVendors.Add(new SelectListItem
            { Text = translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var v in await vendorService.GetAllVendors(showHidden: true))
            model.AvailableVendors.Add(new SelectListItem { Text = v.Name, Value = v.Id });

        //product types
        model.AvailableProductTypes = enumTranslationService.ToSelectList(ProductType.SimpleProduct).ToList();
        model.AvailableProductTypes.Insert(0,
            new SelectListItem { Text = translationService.GetResource("Admin.Common.All"), Value = " " });
        return model;
    }

    public virtual async Task<(IList<ProductModel> products, int totalCount)> PrepareProductModel(
        CourseModel.AssociateProductToCourseModel model, int pageIndex, int pageSize)
    {
        var products = await productService.PrepareProductList(model.SearchCategoryId, model.SearchBrandId,
            model.SearchCollectionId, model.SearchStoreId, model.SearchVendorId, model.SearchProductTypeId,
            model.SearchProductName, pageIndex, pageSize);
        return (products.Select(x => x.ToModel()).ToList(), products.TotalCount);
    }
}