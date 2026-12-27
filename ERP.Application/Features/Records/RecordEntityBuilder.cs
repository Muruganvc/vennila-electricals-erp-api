using System.Text.Json;
using ERP.Domain.Entities;

namespace ERP.Application.Features.Records;

internal sealed class RecordEntityBuilder<TEntity>(TEntity entity)
    where TEntity : Entity
{
    private readonly TEntity _entity = entity;

    public RecordEntityBuilder<TEntity> WithValues(JsonElement body, bool updating = false)
    {
        RecordBuilder.Apply(_entity, body, updating);
        return this;
    }

    public TEntity Build() => _entity;
}
