using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Cms;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Blogs;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Domain.Media;
using Grand.Domain.News;
using Grand.Domain.Vendors;
using Grand.Infrastructure;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Mediator;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Blogs;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Models.Courses;
using Grand.Web.AdminShared.Models.News;
using Grand.Web.AdminShared.Models.Vendors;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Assert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class PictureOwnershipTests
{
    private const string Own = "own-picture";
    private const string Legacy = "legacy-picture";
    private const string Foreign = "foreign-picture";
    private const string Imported = "imported-picture";

    private readonly Dictionary<string, Picture> _pictures = new();
    private readonly Mock<IPictureService> _pictureServiceMock = new();
    private readonly Mock<ISeNameService> _seNameServiceMock = new();
    private readonly Mock<IDiscountService> _discountServiceMock = new();
    private readonly Mock<IDateTimeService> _dateTimeServiceMock = new();
    private readonly Mock<IContextAccessor> _contextAccessorMock = new();

    public PictureOwnershipTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<CategoryProfile>();
            cfg.AddProfile<BrandProfile>();
            cfg.AddProfile<CollectionProfile>();
            cfg.AddProfile<BlogPostProfile>();
            cfg.AddProfile<NewsItemProfile>();
            cfg.AddProfile<VendorProfile>();
            cfg.AddProfile<AddressProfile>();
            cfg.AddProfile<CourseProfile>();
            cfg.AddProfile<CourseLessonProfile>();
        }));

        _pictureServiceMock.Setup(x => x.GetPictureById(It.IsAny<string>()))
            .ReturnsAsync((string id) => id != null && _pictures.TryGetValue(id, out var p) ? p : null);
        _discountServiceMock.Setup(x => x.GetDiscountsQuery(It.IsAny<DiscountType?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount>());

        _contextAccessorMock.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());

        //a picture of a product, and a picture imported for another record, which carries no reference
        AddPicture(Foreign, Reference.Product, "product-1");
        AddPicture(Imported);
    }

    private Picture AddPicture(string id, Reference reference = Reference.None, string objectId = "")
    {
        var picture = new Picture { Id = id, Reference = reference, ObjectId = objectId };
        _pictures[id] = picture;
        return picture;
    }

    private void VerifyUntouched(string pictureId)
    {
        _pictureServiceMock.Verify(x => x.DeletePicture(_pictures[pictureId]), Times.Never);
        _pictureServiceMock.Verify(x => x.SetSeoFilename(_pictures[pictureId], It.IsAny<string>()), Times.Never);
    }

    private void VerifyDeleted(string pictureId) =>
        _pictureServiceMock.Verify(x => x.DeletePicture(_pictures[pictureId]), Times.Once);

    #region PictureOwnership

    [TestMethod]
    public async Task AcceptPictureId_PictureOfAnotherRecord_KeepsCurrent()
    {
        AddPicture("other-category", Reference.Category, "cat-2");

        Assert.AreEqual(Own, await _pictureServiceMock.Object.AcceptPictureId(Foreign, Own, Reference.Category, "cat-1"));
        Assert.AreEqual(Own,
            await _pictureServiceMock.Object.AcceptPictureId("other-category", Own, Reference.Category, "cat-1"));
    }

    [TestMethod]
    public async Task AcceptPictureId_PictureWithoutReference_KeepsCurrent()
    {
        var result = await _pictureServiceMock.Object.AcceptPictureId(Imported, "", Reference.Category, "cat-1");

        Assert.AreEqual("", result);
    }

    [TestMethod]
    public async Task AcceptPictureId_UnknownPicture_KeepsCurrent()
    {
        var result = await _pictureServiceMock.Object.AcceptPictureId("missing", Own, Reference.Category, "cat-1");

        Assert.AreEqual(Own, result);
    }

    [TestMethod]
    public async Task AcceptPictureId_UploadOfTheRecordCurrentAndEmpty_AreAccepted()
    {
        AddPicture(Own, Reference.Category, "cat-1");
        AddPicture(Legacy);

        Assert.AreEqual(Own, await _pictureServiceMock.Object.AcceptPictureId(Own, Legacy, Reference.Category, "cat-1"));
        Assert.AreEqual(Legacy,
            await _pictureServiceMock.Object.AcceptPictureId(Legacy, Legacy, Reference.Category, "cat-1"));
        Assert.AreEqual("", await _pictureServiceMock.Object.AcceptPictureId("", Own, Reference.Category, "cat-1"));
    }

    [TestMethod]
    public async Task DeleteReplacedPicture_PictureOfAnotherRecord_IsNotDeleted()
    {
        await _pictureServiceMock.Object.DeleteReplacedPicture(Foreign, "", Reference.Category, "cat-1");

        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task DeleteReplacedPicture_OwnPicture_IsDeleted()
    {
        AddPicture(Own, Reference.Category, "cat-1");

        await _pictureServiceMock.Object.DeleteReplacedPicture(Own, "", Reference.Category, "cat-1");

        VerifyDeleted(Own);
    }

    [TestMethod]
    public async Task DeleteReplacedPicture_PictureWithoutReference_IsDeleted()
    {
        //older installs stored sample news pictures with the item id but no reference
        AddPicture(Legacy, Reference.None, "news-1");

        await _pictureServiceMock.Object.DeleteReplacedPicture(Legacy, "", Reference.News, "news-1");

        VerifyDeleted(Legacy);
    }

    [TestMethod]
    public async Task DeleteReplacedPicture_PictureWithoutOwner_IsDeleted()
    {
        await _pictureServiceMock.Object.DeleteReplacedPicture(Imported, "", Reference.Category, "cat-1");

        VerifyDeleted(Imported);
    }

    [TestMethod]
    public async Task DeleteReplacedPicture_PictureWithoutReferenceOfAnotherRecord_IsNotDeleted()
    {
        AddPicture(Legacy, Reference.None, "news-2");

        await _pictureServiceMock.Object.DeleteReplacedPicture(Legacy, "", Reference.Category, "cat-1");

        VerifyUntouched(Legacy);
    }

    [TestMethod]
    public async Task AcceptPictureId_PictureWithoutReferenceSavedForTheRecord_IsAccepted()
    {
        AddPicture(Legacy, Reference.None, "news-1");

        Assert.AreEqual(Legacy, await _pictureServiceMock.Object.AcceptPictureId(Legacy, "", Reference.News, "news-1"));
    }

    [TestMethod]
    public async Task UpdatePictureSeoName_PictureOfAnotherRecord_IsNotRenamed()
    {
        AddPicture(Legacy, Reference.None, "news-2");

        await _pictureServiceMock.Object.UpdatePictureSeoName(Foreign, Reference.Category, "cat-1", "name");
        await _pictureServiceMock.Object.UpdatePictureSeoName(Legacy, Reference.Category, "cat-1", "name");

        VerifyUntouched(Foreign);
        VerifyUntouched(Legacy);
    }

    [TestMethod]
    public async Task UpdatePictureSeoName_OwnAndUnownedPicture_AreRenamed()
    {
        AddPicture(Own, Reference.Category, "cat-1");
        _pictureServiceMock.Setup(x => x.GetPictureSeName("name")).Returns("name");

        await _pictureServiceMock.Object.UpdatePictureSeoName(Own, Reference.Category, "cat-1", "name");
        await _pictureServiceMock.Object.UpdatePictureSeoName(Imported, Reference.Category, "cat-1", "name");

        _pictureServiceMock.Verify(x => x.SetSeoFilename(_pictures[Own], "name"), Times.Once);
        _pictureServiceMock.Verify(x => x.SetSeoFilename(_pictures[Imported], "name"), Times.Once);
    }

    #endregion

    #region Category

    private CategoryViewModelService CreateCategoryService() => new(
        new Mock<ICategoryService>().Object, new Mock<IProductCategoryService>().Object,
        new Mock<ICategoryLayoutService>().Object, _discountServiceMock.Object,
        new Mock<IRequestTranslationService>().Object, new Mock<IStoreService>().Object,
        _pictureServiceMock.Object, new Mock<IProductService>().Object, new Mock<IVendorService>().Object,
        new CatalogSettings(), _seNameServiceMock.Object, new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    public async Task Category_Insert_PostedPictureId_IsIgnored()
    {
        var category = await CreateCategoryService().InsertCategoryModel(
            new CategoryModel { Name = "c", PictureId = Imported }, null);

        Assert.AreEqual("", category.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Category_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Category, "cat-1");
        var category = new Category { Id = "cat-1", Name = "c", PictureId = Own };

        await CreateCategoryService().UpdateCategoryModel(category,
            new CategoryModel { Id = "cat-1", Name = "c", PictureId = postedId }, null);

        Assert.AreEqual(Own, category.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Category_Update_ClearingAForeignStoredPicture_DoesNotDeleteIt()
    {
        var category = new Category { Id = "cat-1", Name = "c", PictureId = Foreign };

        await CreateCategoryService().UpdateCategoryModel(category,
            new CategoryModel { Id = "cat-1", Name = "c", PictureId = "" }, null);

        Assert.AreEqual("", category.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task Category_Update_KeepingAForeignStoredPicture_DoesNotRenameIt()
    {
        var category = new Category { Id = "cat-1", Name = "c", PictureId = Foreign };

        await CreateCategoryService().UpdateCategoryModel(category,
            new CategoryModel { Id = "cat-1", Name = "c", PictureId = Foreign }, null);

        Assert.AreEqual(Foreign, category.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task Category_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Category, "cat-1");
        var category = new Category { Id = "cat-1", Name = "c", PictureId = Legacy };

        await CreateCategoryService().UpdateCategoryModel(category,
            new CategoryModel { Id = "cat-1", Name = "c", PictureId = Own }, null);

        Assert.AreEqual(Own, category.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region Brand

    private BrandViewModelService CreateBrandService() => new(
        new Mock<IBrandService>().Object, new Mock<IBrandLayoutService>().Object, _pictureServiceMock.Object,
        _discountServiceMock.Object, _dateTimeServiceMock.Object, _contextAccessorMock.Object,
        _seNameServiceMock.Object, new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    public async Task Brand_Insert_PostedPictureId_IsIgnored()
    {
        var brand = await CreateBrandService().InsertBrandModel(new BrandModel { Name = "b", PictureId = Imported });

        Assert.AreEqual("", brand.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Brand_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Brand, "brand-1");
        var brand = new Brand { Id = "brand-1", Name = "b", PictureId = Own };

        await CreateBrandService().UpdateBrandModel(brand,
            new BrandModel { Id = "brand-1", Name = "b", PictureId = postedId });

        Assert.AreEqual(Own, brand.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Brand_Update_ClearingAForeignStoredPicture_DoesNotDeleteIt()
    {
        var brand = new Brand { Id = "brand-1", Name = "b", PictureId = Foreign };

        await CreateBrandService().UpdateBrandModel(brand,
            new BrandModel { Id = "brand-1", Name = "b", PictureId = "" });

        Assert.AreEqual("", brand.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task Brand_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Brand, "brand-1");
        var brand = new Brand { Id = "brand-1", Name = "b", PictureId = Legacy };

        await CreateBrandService().UpdateBrandModel(brand,
            new BrandModel { Id = "brand-1", Name = "b", PictureId = Own });

        Assert.AreEqual(Own, brand.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region Collection

    private CollectionViewModelService CreateCollectionService() => new(
        new Mock<ICollectionService>().Object, new Mock<IProductCollectionService>().Object,
        new Mock<ICollectionLayoutService>().Object, new Mock<IProductService>().Object,
        new Mock<IStoreService>().Object, _pictureServiceMock.Object, new Mock<IRequestTranslationService>().Object,
        _discountServiceMock.Object, new Mock<IVendorService>().Object, _contextAccessorMock.Object,
        _seNameServiceMock.Object, new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    public async Task Collection_Insert_PostedPictureId_IsIgnored()
    {
        var collection = await CreateCollectionService().InsertCollectionModel(
            new CollectionModel { Name = "c", PictureId = Imported });

        Assert.AreEqual("", collection.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Collection_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Collection, "col-1");
        var collection = new Collection { Id = "col-1", Name = "c", PictureId = Own };

        await CreateCollectionService().UpdateCollectionModel(collection,
            new CollectionModel { Id = "col-1", Name = "c", PictureId = postedId });

        Assert.AreEqual(Own, collection.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Collection_Update_ClearingAForeignStoredPicture_DoesNotDeleteIt()
    {
        var collection = new Collection { Id = "col-1", Name = "c", PictureId = Foreign };

        await CreateCollectionService().UpdateCollectionModel(collection,
            new CollectionModel { Id = "col-1", Name = "c", PictureId = "" });

        Assert.AreEqual("", collection.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task Collection_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Collection, "col-1");
        var collection = new Collection { Id = "col-1", Name = "c", PictureId = Legacy };

        await CreateCollectionService().UpdateCollectionModel(collection,
            new CollectionModel { Id = "col-1", Name = "c", PictureId = Own });

        Assert.AreEqual(Own, collection.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region Blog post

    private BlogViewModelService CreateBlogService() => new(
        new Mock<IBlogService>().Object, _dateTimeServiceMock.Object, new Mock<IStoreService>().Object,
        _pictureServiceMock.Object, new Mock<ICustomerService>().Object, new Mock<IRequestTranslationService>().Object,
        new Mock<IProductService>().Object, new Mock<IVendorService>().Object, _contextAccessorMock.Object,
        _seNameServiceMock.Object, new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    public async Task Blog_Insert_PostedPictureId_IsIgnored()
    {
        var blogPost = await CreateBlogService().InsertBlogPostModel(
            new BlogPostModel { Title = "t", PictureId = Imported });

        Assert.AreEqual("", blogPost.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Blog_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Blog, "blog-1");
        var blogPost = new BlogPost { Id = "blog-1", Title = "t", PictureId = Own };

        await CreateBlogService().UpdateBlogPostModel(
            new BlogPostModel { Id = "blog-1", Title = "t", PictureId = postedId }, blogPost);

        Assert.AreEqual(Own, blogPost.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Blog_Update_ClearingAForeignStoredPicture_DoesNotDeleteIt()
    {
        var blogPost = new BlogPost { Id = "blog-1", Title = "t", PictureId = Foreign };

        await CreateBlogService().UpdateBlogPostModel(
            new BlogPostModel { Id = "blog-1", Title = "t", PictureId = "" }, blogPost);

        Assert.AreEqual("", blogPost.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task Blog_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Blog, "blog-1");
        var blogPost = new BlogPost { Id = "blog-1", Title = "t", PictureId = Legacy };

        await CreateBlogService().UpdateBlogPostModel(
            new BlogPostModel { Id = "blog-1", Title = "t", PictureId = Own }, blogPost);

        Assert.AreEqual(Own, blogPost.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region News item

    private NewsViewModelService CreateNewsService() => new(
        new Mock<INewsService>().Object, _dateTimeServiceMock.Object, new Mock<IRequestTranslationService>().Object,
        _pictureServiceMock.Object, new Mock<ICustomerService>().Object, _seNameServiceMock.Object);

    [TestMethod]
    public async Task News_Insert_PostedPictureId_IsIgnored()
    {
        var newsItem = await CreateNewsService().InsertNewsItemModel(
            new NewsItemModel { Title = "t", PictureId = Imported });

        Assert.AreEqual("", newsItem.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task News_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.News, "news-1");
        var newsItem = new NewsItem { Id = "news-1", Title = "t", PictureId = Own };

        await CreateNewsService().UpdateNewsItemModel(newsItem,
            new NewsItemModel { Id = "news-1", Title = "t", PictureId = postedId });

        Assert.AreEqual(Own, newsItem.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task News_Update_ClearingAForeignStoredPicture_DoesNotDeleteIt()
    {
        var newsItem = new NewsItem { Id = "news-1", Title = "t", PictureId = Foreign };

        await CreateNewsService().UpdateNewsItemModel(newsItem,
            new NewsItemModel { Id = "news-1", Title = "t", PictureId = "" });

        Assert.AreEqual("", newsItem.PictureId);
        VerifyUntouched(Foreign);
    }

    [TestMethod]
    public async Task News_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy, Reference.None, "news-1");
        AddPicture(Own, Reference.News, "news-1");
        var newsItem = new NewsItem { Id = "news-1", Title = "t", PictureId = Legacy };

        await CreateNewsService().UpdateNewsItemModel(newsItem,
            new NewsItemModel { Id = "news-1", Title = "t", PictureId = Own });

        Assert.AreEqual(Own, newsItem.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region Vendor

    private VendorViewModelService CreateVendorService() => new(
        _discountServiceMock.Object, new Mock<IVendorService>().Object, new Mock<ICustomerService>().Object,
        new Mock<IRequestTranslationService>().Object, _dateTimeServiceMock.Object, new Mock<ICountryService>().Object,
        new Mock<IStoreService>().Object, _pictureServiceMock.Object, new Mock<IMediator>().Object,
        new VendorSettings(), _seNameServiceMock.Object);

    [TestMethod]
    public async Task Vendor_Insert_PostedPictureId_IsIgnored()
    {
        var vendor = await CreateVendorService().InsertVendorModel(new VendorModel { Name = "v", PictureId = Imported });

        Assert.AreEqual("", vendor.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Vendor_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Vendor, "vendor-1");
        var vendor = new Vendor { Id = "vendor-1", Name = "v", PictureId = Own };

        await CreateVendorService().UpdateVendorModel(vendor,
            new VendorModel { Id = "vendor-1", Name = "v", PictureId = postedId });

        Assert.AreEqual(Own, vendor.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Vendor_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Vendor, "vendor-1");
        var vendor = new Vendor { Id = "vendor-1", Name = "v", PictureId = Legacy };

        await CreateVendorService().UpdateVendorModel(vendor,
            new VendorModel { Id = "vendor-1", Name = "v", PictureId = Own });

        Assert.AreEqual(Own, vendor.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion

    #region Course and lesson

    private CourseViewModelService CreateCourseService() => new(
        new Mock<ICourseService>().Object, new Mock<ICourseLevelService>().Object,
        new Mock<ICourseLessonService>().Object, new Mock<ICourseSubjectService>().Object, _pictureServiceMock.Object,
        new Mock<IRequestTranslationService>().Object, new Mock<IProductCourseService>().Object,
        new Mock<IDownloadService>().Object, new Mock<IProductService>().Object, new Mock<IStoreService>().Object,
        new Mock<IVendorService>().Object, _seNameServiceMock.Object, new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    public async Task Course_Insert_PostedPictureId_IsIgnored()
    {
        var course = await CreateCourseService().InsertCourseModel(new CourseModel { Name = "c", PictureId = Imported });

        Assert.AreEqual("", course.PictureId);
        VerifyUntouched(Imported);
    }

    [TestMethod]
    [DataRow(Foreign)]
    [DataRow(Imported)]
    public async Task Course_Update_PictureOfAnotherRecord_IsIgnored(string postedId)
    {
        AddPicture(Own, Reference.Course, "course-1");
        var course = new Course { Id = "course-1", Name = "c", PictureId = Own };

        await CreateCourseService().UpdateCourseModel(course,
            new CourseModel { Id = "course-1", Name = "c", PictureId = postedId });

        Assert.AreEqual(Own, course.PictureId);
        _pictureServiceMock.Verify(x => x.DeletePicture(It.IsAny<Picture>()), Times.Never);
        VerifyUntouched(postedId);
    }

    [TestMethod]
    public async Task Course_Update_OwnUpload_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Course, "course-1");
        var course = new Course { Id = "course-1", Name = "c", PictureId = Legacy };

        await CreateCourseService().UpdateCourseModel(course,
            new CourseModel { Id = "course-1", Name = "c", PictureId = Own });

        Assert.AreEqual(Own, course.PictureId);
        VerifyDeleted(Legacy);
    }

    [TestMethod]
    public async Task Lesson_Insert_UploadForItsCourse_IsKept()
    {
        AddPicture(Own, Reference.Course, "course-1");

        var lesson = await CreateCourseService().InsertCourseLessonModel(
            new CourseLessonModel { Name = "l", CourseId = "course-1", PictureId = Own });

        Assert.AreEqual(Own, lesson.PictureId);
    }

    [TestMethod]
    public async Task Lesson_Insert_PictureOfAnotherRecord_IsIgnored()
    {
        var lesson = await CreateCourseService().InsertCourseLessonModel(
            new CourseLessonModel { Name = "l", CourseId = "course-1", PictureId = Foreign });

        Assert.IsTrue(string.IsNullOrEmpty(lesson.PictureId));
    }

    [TestMethod]
    public async Task Lesson_Update_UploadForAnotherCourse_IsIgnored()
    {
        AddPicture(Own, Reference.Course, "course-1");
        AddPicture("other-course", Reference.Course, "course-2");
        var lesson = new CourseLesson { Id = "lesson-1", CourseId = "course-1", Name = "l", PictureId = Own };

        //a posted course id does not let the lesson take a picture of another course
        await CreateCourseService().UpdateCourseLessonModel(lesson,
            new CourseLessonModel { Id = "lesson-1", CourseId = "course-2", Name = "l", PictureId = "other-course" });

        Assert.AreEqual(Own, lesson.PictureId);
        VerifyUntouched(Own);
    }

    [TestMethod]
    public async Task Lesson_Update_UploadForItsCourse_ReplacesThePreviousPicture()
    {
        AddPicture(Legacy);
        AddPicture(Own, Reference.Course, "course-1");
        var lesson = new CourseLesson { Id = "lesson-1", CourseId = "course-1", Name = "l", PictureId = Legacy };

        await CreateCourseService().UpdateCourseLessonModel(lesson,
            new CourseLessonModel { Id = "lesson-1", CourseId = "course-1", Name = "l", PictureId = Own });

        Assert.AreEqual(Own, lesson.PictureId);
        VerifyDeleted(Legacy);
    }

    #endregion
}
