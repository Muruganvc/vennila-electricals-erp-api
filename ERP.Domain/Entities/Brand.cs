namespace ERP.Domain.Entities;

public sealed class Brand : AuditedEntity
{
    public string Name { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? ContactNumber { get; set; }
    public bool IsActive { get; set; } = true;
}