using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Inventory;

public sealed record StockAdjustmentRequest(long ProductId, decimal QuantityDelta, string Reason);
public sealed record AdjustStockCommand(StockAdjustmentRequest Request) : IRequest<OperationResult<bool>>;

public sealed class StockAdjustmentValidator : AbstractValidator<AdjustStockCommand>
{
    public StockAdjustmentValidator()
    {
        RuleFor(command => command.Request.ProductId).NotEmpty();
        RuleFor(command => command.Request.QuantityDelta).NotEqual(0).WithMessage("A non-zero adjustment is required.");
        RuleFor(command => command.Request.Reason).NotEmpty().MaximumLength(1000);
    }
}

public sealed class AdjustStockHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<AdjustStockCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(AdjustStockCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var product = await unitOfWork.Repository<Product>().FindAsync(cancellationToken, request.ProductId)
            ;
        if (product is null)
            return OperationResult<bool>.ValidationFailure("The selected product does not exist.");
        var location = await unitOfWork.Repository<StockLocation>().Query().Where(item => item.IsActive)
            .OrderBy(item => item.Id).FirstOrDefaultAsync(cancellationToken);
        if (location is null)
            return OperationResult<bool>.ValidationFailure("Create an active stock location before adjusting stock.");

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var repository = unitOfWork.Repository<StockBalance>();
            var balance = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(
                item => item.ProductId == product.Id && item.StockLocationId == location.Id, token);
            var previous = balance?.Quantity ?? product.OpeningStock;
            var next = previous + request.QuantityDelta;
            if (next < 0)
                return OperationResult<bool>.ValidationFailure("The adjustment would make stock negative.");
            if (balance is null)
            {
                balance = new StockBalance { ProductId = product.Id, StockLocationId = location.Id, Quantity = next };
                await repository.AddAsync(balance, token);
                if (product.OpeningStock > 0)
                    await unitOfWork.Repository<StockMovement>().AddAsync(new StockMovement
                    {
                        ProductId = product.Id,
                        StockLocationId = location.Id,
                        MovementType = "Opening",
                        QuantityIn = product.OpeningStock,
                        BalanceAfter = product.OpeningStock,
                        ReferenceType = "Opening",
                        ReferenceId = product.Id,
                        ReferenceNumber = $"OPEN-{product.Id}"
                    }, token);
            }
            else
            {
                balance.Quantity = next;
                repository.Update(balance);
            }
            await unitOfWork.Repository<StockMovement>().AddAsync(new StockMovement
            {
                ProductId = product.Id,
                StockLocationId = location.Id,
                MovementType = "Adjustment",
                QuantityIn = request.QuantityDelta > 0 ? request.QuantityDelta : 0,
                QuantityOut = request.QuantityDelta < 0 ? Math.Abs(request.QuantityDelta) : 0,
                BalanceAfter = next,
                ReferenceType = "Adjustment",
                ReferenceNumber = $"ADJ-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}",
                Note = request.Reason.Trim(),
                OccurredAt = DateTimeOffset.UtcNow
            }, token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}
