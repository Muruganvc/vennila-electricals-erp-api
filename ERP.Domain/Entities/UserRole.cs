namespace ERP.Domain.Entities;

public sealed class UserRole
{
    public long UserId { get; set; }
    public long RoleId { get; set; }
    public DateTimeOffset AssignedAt { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}