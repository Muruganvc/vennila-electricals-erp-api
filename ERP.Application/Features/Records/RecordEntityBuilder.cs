namespace ERP.Application.Features.Records;

internal sealed class RecordEntityBuilder<TEntity>(TEntity entity)
    where TEntity : Entity
{
    private readonly TEntity _entity = entity;

    /// <summary>Applies writable values from a JSON object to the entity being built.</summary>
    public RecordEntityBuilder<TEntity> WithValues(JsonElement body, bool updating = false)
    {
        RecordBuilder.Apply(_entity, body, updating);
        return this;
    }

    /// <summary>Returns the entity populated by this builder.</summary>
    public TEntity Build() => _entity;
}
