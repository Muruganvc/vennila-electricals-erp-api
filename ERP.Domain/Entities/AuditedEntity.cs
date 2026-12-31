namespace ERP.Domain.Entities;

public abstract class AuditedEntity : Entity, IVersionedEntity
{
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public long Version { get; set; } = 1;
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}
