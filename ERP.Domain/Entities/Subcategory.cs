namespace ERP.Domain.Entities;

public sealed class Subcategory : AuditedEntity
{
    public long CategoryId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}