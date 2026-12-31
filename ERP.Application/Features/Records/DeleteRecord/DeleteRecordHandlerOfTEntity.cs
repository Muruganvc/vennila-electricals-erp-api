namespace ERP.Application.Features.Records;

public sealed class DeleteRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<DeleteRecordCommand<TEntity>, OperationResult<bool>>
    where TEntity : Entity
{
    /// <summary>Deletes the requested entity when it exists and the operation is permitted.</summary>
    public async Task<OperationResult<bool>> Handle(DeleteRecordCommand<TEntity> request, CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<TEntity>();
        var entity = await repository.FindAsync(cancellationToken, request.Id);
        if (entity is null)
            return OperationResult<bool>.Success(false);
        if (entity is Role { IsSystem: true })
            return OperationResult<bool>.ValidationFailure("Built-in roles cannot be deleted.");

        repository.Remove(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }
}
