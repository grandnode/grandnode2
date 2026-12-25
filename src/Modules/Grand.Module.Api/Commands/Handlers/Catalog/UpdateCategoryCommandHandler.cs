using Grand.Module.Api.Commands.Models.Catalog;
using Grand.Module.Api.DTOs.Catalog;
using Grand.Module.Api.Extensions;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Mediator;

namespace Grand.Module.Api.Commands.Handlers.Catalog;

public class UpdateCategoryCommandHandler : IRequestHandler<UpdateCategoryCommand, CategoryDto?>
{
    private readonly ICategoryService _categoryService;
    private readonly IPictureService _pictureService;
    private readonly ISlugService _slugService;
    private readonly ISeNameService _seNameService;
    public UpdateCategoryCommandHandler(
        ICategoryService categoryService,
        ISlugService slugService,
        IPictureService pictureService,
        ISeNameService seNameService)
    {
        _categoryService = categoryService;
        _slugService = slugService;
        _pictureService = pictureService;
        _seNameService = seNameService;
    }

    public async Task<CategoryDto?> Handle(UpdateCategoryCommand request, CancellationToken cancellationToken)
    {
        var category = await _categoryService.GetCategoryById(request.Model.Id);
        if (category == null)
            return null;
        var prevPictureId = category.PictureId;
        category = request.Model.ToEntity(category);
        category.PictureId = await _pictureService.AcceptPictureId(category.PictureId, prevPictureId, Reference.Category, category.Id);
        request.Model.SeName = await _seNameService.ValidateSeName(category, request.Model.SeName, category.Name, true);
        category.SeName = request.Model.SeName;
        await _categoryService.UpdateCategory(category);
        //search engine name
        await _slugService.SaveSlug(category, request.Model.SeName, "");
        await _categoryService.UpdateCategory(category);
        //delete an old picture (if deleted or updated)
        await _pictureService.DeleteReplacedPicture(prevPictureId, category.PictureId, Reference.Category, category.Id);

        //update picture seo file name
        await _pictureService.UpdatePictureSeoName(category.PictureId, Reference.Category, category.Id, category.Name);

        return category.ToModel();
    }
}