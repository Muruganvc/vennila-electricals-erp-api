namespace ERP.Domain.Entities;

public sealed class RolePermission
{
    public long RoleId { get; set; }
    public long PermissionId { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}