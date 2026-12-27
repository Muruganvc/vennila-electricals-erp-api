namespace ERP.Domain.Entities;

public abstract class Entity
{
    public long Id { get; set; }
}

public abstract class AuditedEntity : Entity, IVersionedEntity
{
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public long Version { get; set; } = 1;
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}

public abstract class VersionedEntity : Entity, IVersionedEntity
{
    public DateTimeOffset CreatedAt { get; set; }
    public long Version { get; set; } = 1;
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}

public abstract class ActorEntity : Entity
{
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}

public abstract class CreatedEntity : Entity
{
    public DateTimeOffset CreatedAt { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}