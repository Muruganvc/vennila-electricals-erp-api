namespace ERP.Application.Abstractions.Persistence;

public interface IUnitOfWork
{
    /// <summary>Gets the repository for the requested entity type.</summary>
    IRepository<TEntity> Repository<TEntity>() where TEntity : class;

    /// <summary>Persists pending changes and returns the number of affected entries.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Allocates the next invoice sequence value for a document type and prefix.</summary>
    Task<long> NextInvoiceSequenceAsync(string documentType, string prefix, CancellationToken cancellationToken = default);

    /// <summary>Executes an operation atomically and commits its changes on success.</summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default);
}