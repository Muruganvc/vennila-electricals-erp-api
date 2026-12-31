namespace ERP.Domain.Entities;

public abstract class ActorEntity : Entity
{
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}
