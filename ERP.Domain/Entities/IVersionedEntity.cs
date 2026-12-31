namespace ERP.Domain.Entities;

public interface IVersionedEntity
{
    /// <summary>Gets or sets the entity's optimistic-concurrency version.</summary>
    long Version { get; set; }
}