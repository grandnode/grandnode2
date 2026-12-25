using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.DTOs.Catalog;

public class SafetyContactDto
{
    [NoHtml]
    public string? Name { get; set; }
    [NoHtml]
    public string? PostalAddress { get; set; }
    [NoHtml]
    public string? ElectronicAddress { get; set; }
}
