namespace ERP.Application.Abstractions.Persistence;

public interface IRepository<TEntity> where TEntity : class
{
    /// <summary>Returns a query for the entity set, optionally excluding tracked entities.</summary>
    IQueryable<TEntity> Query(bool asNoTracking = true);

    /// <summary>Loads all entities, optionally without tracking.</summary>
    Task<List<TEntity>> ListAsync(bool asNoTracking = true, CancellationToken cancellationToken = default);

    /// <summary>Loads entities matching the supplied predicate.</summary>
    Task<IReadOnlyList<TEntity>> GetListByIdAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default);

    /// <summary>Finds an entity by its primary-key values.</summary>
    ValueTask<TEntity?> FindAsync(CancellationToken cancellationToken = default, params object[] keyValues);

    /// <summary>Adds an entity to the current unit of work.</summary>
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>Adds multiple entities to the current unit of work.</summary>
    Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    /// <summary>Marks an entity as modified.</summary>
    void Update(TEntity entity);

    /// <summary>Marks an entity for deletion.</summary>
    void Remove(TEntity entity);
}