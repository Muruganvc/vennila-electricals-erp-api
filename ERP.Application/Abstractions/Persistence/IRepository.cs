using System.Linq.Expressions;

namespace ERP.Application.Abstractions.Persistence;

public interface IRepository<TEntity> where TEntity : class
{
    IQueryable<TEntity> Query(bool asNoTracking = true);
    Task<List<TEntity>> ListAsync(bool asNoTracking = true, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TEntity>> GetListByIdAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default);
    ValueTask<TEntity?> FindAsync(CancellationToken cancellationToken = default, params object[] keyValues);
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);
    void Update(TEntity entity);
    void Remove(TEntity entity);
}