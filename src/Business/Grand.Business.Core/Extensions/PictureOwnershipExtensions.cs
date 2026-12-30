using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Media;

namespace Grand.Business.Core.Extensions;

//a picture id is public (it is part of the storefront file name), so a record takes a posted one only when it is
//its current picture or one uploaded for it, which carries the record's reference and id
public static class PictureOwnershipExtensions
{
    //a picture saved with the record's id but no reference (older installs) is uploaded for the record as well
    public static bool IsOwnedBy(this Picture? picture, Reference reference, string? ownerId) =>
        picture != null && !string.IsNullOrEmpty(ownerId) && picture.ObjectId == ownerId &&
        (picture.Reference == reference || picture.Reference == Reference.None);

    //a picture saved before uploads carried their record, or by an import, has no owner at all and belongs to
    //the record that shows it
    public static bool IsOwnedOrUnowned(this Picture? picture, Reference reference, string? ownerId) =>
        picture.IsOwnedBy(reference, ownerId) ||
        picture is { Reference: Reference.None } && string.IsNullOrEmpty(picture.ObjectId);

    public static async Task<bool> MayUsePicture(this IPictureService pictureService, string? pictureId,
        string? currentId, Reference reference, string? ownerId)
    {
        if (string.IsNullOrEmpty(pictureId) || pictureId == currentId) return true;

        var picture = await pictureService.GetPictureById(pictureId);
        return picture.IsOwnedBy(reference, ownerId);
    }

    //the posted id when the record may use it, otherwise the one the record already has
    public static async Task<string?> AcceptPictureId(this IPictureService pictureService, string? postedId,
        string? currentId, Reference reference, string? ownerId) =>
        await pictureService.MayUsePicture(postedId, currentId, reference, ownerId) ? postedId : currentId;

    public static async Task DeleteReplacedPicture(this IPictureService pictureService, string? previousId,
        string? currentId, Reference reference, string? ownerId)
    {
        if (string.IsNullOrEmpty(previousId) || previousId == currentId) return;

        var picture = await pictureService.GetPictureById(previousId);
        if (picture.IsOwnedOrUnowned(reference, ownerId))
            await pictureService.DeletePicture(picture!);
    }

    //the file name of a picture follows the record's name, so a record renames only its own picture
    public static async Task UpdatePictureSeoName(this IPictureService pictureService, string? pictureId,
        Reference reference, string? ownerId, string name)
    {
        if (string.IsNullOrEmpty(pictureId)) return;

        var picture = await pictureService.GetPictureById(pictureId);
        if (picture.IsOwnedOrUnowned(reference, ownerId))
            await pictureService.SetSeoFilename(picture!, pictureService.GetPictureSeName(name));
    }
}
