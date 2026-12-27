using System.Linq.Expressions;
using ERP.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence;

public sealed class Repository<TEntity>(DbContext context) : IRepository<TEntity>
    where TEntity : class
{
    private readonly DbSet<TEntity> _set = context.Set<TEntity>();

    public IQueryable<TEntity> Query(bool asNoTracking = true) =>
        asNoTracking ? _set.AsNoTracking() : _set;

    public Task<List<TEntity>> ListAsync(bool asNoTracking = true, CancellationToken cancellationToken = default) =>
        Query(asNoTracking).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TEntity>> GetListByIdAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        await Query().Where(predicate).ToListAsync(cancellationToken);

    public async ValueTask<TEntity?> FindAsync( CancellationToken cancellationToken = default,
        params object[] keyValues) =>
        await _set.FindAsync(keyValues, cancellationToken);

    public async Task AddAsync(TEntity entity, CancellationToken cancellationToken = default) =>
        await _set.AddAsync(entity, cancellationToken);

    public Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) =>
        _set.AddRangeAsync(entities, cancellationToken);

    public void Update(TEntity entity) => _set.Update(entity);

    public void Remove(TEntity entity) => _set.Remove(entity);
}