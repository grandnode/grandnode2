using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Media;

namespace Grand.Web.AdminShared.Extensions;

//a picture id is public (it is part of the storefront file name), so a posted one is trusted only when it is
//the record's current picture or one uploaded on the record's edit page, which sends the record's reference and id
public static class PictureOwnership
{
    public static bool IsOwnedBy(this Picture? picture, Reference reference, string ownerId) =>
        picture != null && !string.IsNullOrEmpty(ownerId) && picture.Reference == reference &&
        picture.ObjectId == ownerId;

    //the posted id when the record may use it, otherwise the one the record already has
    public static async Task<string?> AcceptPictureId(this IPictureService pictureService, string? postedId,
        string? currentId, Reference reference, string ownerId)
    {
        if (string.IsNullOrEmpty(postedId) || postedId == currentId) return postedId;

        var picture = await pictureService.GetPictureById(postedId);
        return picture.IsOwnedBy(reference, ownerId) ? postedId : currentId;
    }

    //a picture saved before uploads carried their record (or by an import) has no reference and is the record's own
    public static async Task DeleteReplacedPicture(this IPictureService pictureService, string? previousId,
        string? currentId, Reference reference, string ownerId)
    {
        if (string.IsNullOrEmpty(previousId) || previousId == currentId) return;

        var picture = await pictureService.GetPictureById(previousId);
        if (picture == null) return;
        if (picture.Reference == Reference.None || picture.IsOwnedBy(reference, ownerId))
            await pictureService.DeletePicture(picture);
    }
}
