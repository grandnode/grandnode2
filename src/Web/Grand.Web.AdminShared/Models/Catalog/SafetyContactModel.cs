using Grand.Infrastructure.ModelBinding;
using Grand.Infrastructure.Models;
using Grand.Infrastructure.Validators;

namespace Grand.Web.AdminShared.Models.Catalog;

public class SafetyContactModel : BaseModel
{
    [NoHtml]
    [GrandResourceDisplayName("Admin.Catalog.Brands.Fields.SafetyContact.Name")]
    public string? Name { get; set; }

    [NoHtml]
    [GrandResourceDisplayName("Admin.Catalog.Brands.Fields.SafetyContact.PostalAddress")]
    public string? PostalAddress { get; set; }

    [NoHtml]
    [GrandResourceDisplayName("Admin.Catalog.Brands.Fields.SafetyContact.ElectronicAddress")]
    public string? ElectronicAddress { get; set; }
}
