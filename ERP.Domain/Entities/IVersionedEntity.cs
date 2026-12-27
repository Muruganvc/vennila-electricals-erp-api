namespace ERP.Domain.Entities;

public interface IVersionedEntity
{
    long Version { get; set; }
}