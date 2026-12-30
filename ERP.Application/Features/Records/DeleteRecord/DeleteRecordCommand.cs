using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record DeleteRecordCommand<TEntity>(long Id) : IRequest<OperationResult<bool>>
    where TEntity : Entity;

public sealed class DeleteRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<DeleteRecordCommand<TEntity>, OperationResult<bool>>
    where TEntity : Entity
{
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
