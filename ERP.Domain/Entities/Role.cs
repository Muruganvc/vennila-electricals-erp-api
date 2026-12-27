namespace ERP.Domain.Entities;

public sealed class Role : AuditedEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public short RoleLevel { get; set; } = 10;
    public bool IsActive { get; set; } = true;
}