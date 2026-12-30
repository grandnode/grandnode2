using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Infrastructure;
using Grand.Module.Api.DTOs.Catalog;
using Grand.Module.Api.Validators.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Validators.Catalog;

[TestClass]
public class CategoryValidatorPictureTests
{
    private const string NotOwned = "Api.Catalog.Category.Fields.PictureId.NotOwned";

    private readonly Mock<IPictureService> _pictureService = new();
    private readonly CategoryValidator _validator;

    public CategoryValidatorPictureTests()
    {
        var translation = new Mock<ITranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns((string key, string _, string _, bool _) => key);
        var categoryService = new Mock<ICategoryService>();
        categoryService.Setup(x => x.GetCategoryById("cat-1"))
            .ReturnsAsync(new Category { Id = "cat-1", PictureId = "imported" });

        AddPicture("own", Reference.Category, "cat-1");
        AddPicture("foreign", Reference.Product, "product-1");
        AddPicture("imported");

        _validator = new CategoryValidator([], translation.Object, new Mock<IContextAccessor>().Object,
            _pictureService.Object, categoryService.Object, new Mock<ICategoryLayoutService>().Object);
    }

    private void AddPicture(string id, Reference reference = Reference.None, string objectId = "") =>
        _pictureService.Setup(x => x.GetPictureById(id))
            .ReturnsAsync(new Picture { Id = id, Reference = reference, ObjectId = objectId });

    private async Task<bool> Refused(string? id, string pictureId) =>
        (await _validator.ValidateAsync(new CategoryDto { Id = id!, Name = "c", PictureId = pictureId }))
        .Errors.Any(x => x.ErrorMessage == NotOwned);

    [TestMethod]
    [DataRow("own")]
    [DataRow("imported")]
    public async Task UploadForTheCategoryOrItsCurrentPicture_IsAccepted(string pictureId)
    {
        Assert.IsFalse(await Refused("cat-1", pictureId));
    }

    [TestMethod]
    public async Task PictureOfAnotherRecord_IsRefused()
    {
        Assert.IsTrue(await Refused("cat-1", "foreign"));
    }

    [TestMethod]
    public async Task NewCategoryWithAPicture_IsRefused()
    {
        Assert.IsTrue(await Refused(null, "imported"));
    }
}
