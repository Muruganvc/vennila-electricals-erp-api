namespace ERP.Infrastructure.Persistence;

public sealed class Repository<TEntity>(DbContext context) : IRepository<TEntity>
    where TEntity : class
{
    private readonly DbSet<TEntity> _set = context.Set<TEntity>();

    /// <summary>Returns a query for the entity set, optionally excluding tracked entities.</summary>
    public IQueryable<TEntity> Query(bool asNoTracking = true) =>
        asNoTracking ? _set.AsNoTracking() : _set;

    /// <summary>Loads all entities, optionally without tracking.</summary>
    public Task<List<TEntity>> ListAsync(bool asNoTracking = true, CancellationToken cancellationToken = default) =>
        Query(asNoTracking).ToListAsync(cancellationToken);

    /// <summary>Loads entities matching the supplied predicate without tracking.</summary>
    public async Task<IReadOnlyList<TEntity>> GetListByIdAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        await Query().Where(predicate).ToListAsync(cancellationToken);

    /// <summary>Finds an entity by its primary-key values.</summary>
    public async ValueTask<TEntity?> FindAsync(CancellationToken cancellationToken = default,
        params object[] keyValues) =>
        await _set.FindAsync(keyValues, cancellationToken);

    /// <summary>Adds an entity to the current unit of work.</summary>
    public async Task AddAsync(TEntity entity, CancellationToken cancellationToken = default) =>
        await _set.AddAsync(entity, cancellationToken);

    /// <summary>Adds multiple entities to the current unit of work.</summary>
    public Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) =>
        _set.AddRangeAsync(entities, cancellationToken);

    /// <summary>Marks an entity as modified.</summary>
    public void Update(TEntity entity) => _set.Update(entity);

    /// <summary>Marks an entity for deletion.</summary>
    public void Remove(TEntity entity) => _set.Remove(entity);
}