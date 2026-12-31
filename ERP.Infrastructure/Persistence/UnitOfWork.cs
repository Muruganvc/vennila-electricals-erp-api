namespace ERP.Infrastructure.Persistence;

public sealed class UnitOfWork(DbContext context) : IUnitOfWork
{
    /// <summary>Gets the repository for the requested entity type.</summary>
    public IRepository<TEntity> Repository<TEntity>() where TEntity : class => new Repository<TEntity>(context);

    /// <summary>Persists pending changes and returns the number of affected entries.</summary>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        context.SaveChangesAsync(cancellationToken);

    /// <summary>Allocates the next invoice sequence value within the active database transaction.</summary>
    public async Task<long> NextInvoiceSequenceAsync(string documentType, string prefix, CancellationToken cancellationToken = default)
    {
        var transaction = context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Invoice numbers must be allocated within a database transaction.");
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            INSERT INTO invoice_number_sequences
                (document_type, fiscal_year, prefix, next_number, updated_at, version)
            VALUES (@documentType, 'Global', @prefix, 2, now(), 1)
            ON CONFLICT (document_type, fiscal_year) DO UPDATE
            SET prefix = EXCLUDED.prefix,
                next_number = invoice_number_sequences.next_number + 1,
                updated_at = now(),
                version = invoice_number_sequences.version + 1
            RETURNING next_number - 1;
            """;

        var documentTypeParameter = command.CreateParameter();
        documentTypeParameter.ParameterName = "documentType";
        documentTypeParameter.Value = documentType;
        command.Parameters.Add(documentTypeParameter);

        var prefixParameter = command.CreateParameter();
        prefixParameter.ParameterName = "prefix";
        prefixParameter.Value = prefix;
        command.Parameters.Add(prefixParameter);

        var value = await command.ExecuteScalarAsync(cancellationToken);
        if (value is null or DBNull)
            throw new InvalidOperationException("The invoice number sequence could not be allocated.");
        return Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Runs an operation in a transaction, committing successful results and rolling back failures.</summary>
    public async Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await operation(cancellationToken);
            if (result is IOperationResult { IsSuccess: false })
            {
                await transaction.RollbackAsync(cancellationToken);
                return result;
            }
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception operationException)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(
                    "The database operation failed and its transaction could not be rolled back.",
                    operationException,
                    rollbackException);
            }
            throw;
        }
    }
}