using Grand.Infrastructure.Validators;
using Grand.Module.Api.Models;

namespace Grand.Module.Api.DTOs.Catalog;

public class BrandDto : BaseApiEntityModel
{
    public string? Name { get; set; }
    public string? SeName { get; set; }
    [SanitizeHtml]
    public string? Description { get; set; }
    [SanitizeHtml]
    public string? BottomDescription { get; set; }
    [NoHtml]
    public string? PostalAddress { get; set; }
    [NoHtml]
    public string? ElectronicAddress { get; set; }
    [NoHtml]
    public string? ResponsiblePersonName { get; set; }
    [NoHtml]
    public string? ResponsiblePersonPostalAddress { get; set; }
    [NoHtml]
    public string? ResponsiblePersonElectronicAddress { get; set; }
    public string? BrandLayoutId { get; set; }
    [NoHtml]
    public string? MetaKeywords { get; set; }
    [NoHtml]
    public string? MetaDescription { get; set; }
    [NoHtml]
    public string? MetaTitle { get; set; }
    public string? PictureId { get; set; }
    public int PageSize { get; set; }
    public bool AllowCustomersToSelectPageSize { get; set; }
    public string? PageSizeOptions { get; set; }
    public bool ShowOnHomePage { get; set; }
    public bool IncludeInMenu { get; set; }
    public string? Icon { get; set; }
    public bool Published { get; set; }
    public string? ExternalId { get; set; }
    public int DisplayOrder { get; set; }
}