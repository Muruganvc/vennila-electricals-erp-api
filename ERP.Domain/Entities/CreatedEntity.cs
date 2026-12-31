namespace ERP.Domain.Entities;

public abstract class CreatedEntity : Entity
{
    public DateTimeOffset CreatedAt { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}