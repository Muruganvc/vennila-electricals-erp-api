using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record DeleteRecordCommand<TEntity>(long Id) : IRequest<bool>
    where TEntity : Entity;

public sealed class DeleteRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<DeleteRecordCommand<TEntity>, bool>
    where TEntity : Entity
{
    public async Task<bool> Handle(DeleteRecordCommand<TEntity> request, CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<TEntity>();
        var entity = await repository.FindAsync(cancellationToken, request.Id);
        if (entity is null)
            return false;
        if (entity is Role { IsSystem: true })
            throw new ValidationException("Built-in roles cannot be deleted.");

        repository.Remove(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
