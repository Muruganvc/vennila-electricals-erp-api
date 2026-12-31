namespace ERP.Application.Features.Inventory;

public sealed class TransferStockHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<TransferStockCommand, OperationResult<bool>>
{
    /// <summary>Transfers the requested quantity between stock locations.</summary>
    public async Task<OperationResult<bool>> Handle(TransferStockCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var product = await unitOfWork.Repository<Product>().FindAsync(cancellationToken, request.ProductId)
            ;
        if (product is null)
            return OperationResult<bool>.ValidationFailure("The selected product does not exist.");
        var locations = await unitOfWork.Repository<StockLocation>().Query()
            .Where(item => item.IsActive && (item.Id == request.FromLocationId || item.Id == request.ToLocationId))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        if (!locations.ContainsKey(request.FromLocationId) || !locations.ContainsKey(request.ToLocationId))
            return OperationResult<bool>.ValidationFailure("Both stock locations must exist and be active.");
        var primaryLocationId = await unitOfWork.Repository<StockLocation>().Query().Where(item => item.IsActive)
            .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync(cancellationToken);

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var balances = unitOfWork.Repository<StockBalance>();
            var source = await balances.Query(asNoTracking: false).FirstOrDefaultAsync(
                item => item.ProductId == product.Id && item.StockLocationId == request.FromLocationId, token);
            var newSource = false;
            if (source is null && request.FromLocationId == primaryLocationId && product.OpeningStock > 0)
            {
                source = new StockBalance { ProductId = product.Id, StockLocationId = request.FromLocationId, Quantity = product.OpeningStock };
                await balances.AddAsync(source, token);
                newSource = true;
            }
            if (source is null || source.Quantity < request.Quantity)
                return OperationResult<bool>.ValidationFailure("There is not enough stock at the source location.");
            var destination = await balances.Query(asNoTracking: false).FirstOrDefaultAsync(
                item => item.ProductId == product.Id && item.StockLocationId == request.ToLocationId, token);
            var destinationQuantity = (destination?.Quantity ?? 0) + request.Quantity;
            var number = $"TR-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..36];
            var transfer = new StockTransfer
            {
                TransferNumber = number,
                FromLocationId = request.FromLocationId,
                ToLocationId = request.ToLocationId,
                TransferDate = DateTimeOffset.UtcNow,
                Status = "Posted",
                Note = request.Note
            };
            await unitOfWork.Repository<StockTransfer>().AddAsync(transfer, token);
            if (newSource && product.OpeningStock > 0)
                await unitOfWork.Repository<StockMovement>().AddAsync(new StockMovement
                {
                    ProductId = product.Id,
                    StockLocationId = request.FromLocationId,
                    MovementType = "Opening",
                    QuantityIn = product.OpeningStock,
                    BalanceAfter = product.OpeningStock,
                    ReferenceType = "Opening",
                    ReferenceId = product.Id,
                    ReferenceNumber = $"OPEN-{product.Id}"
                }, token);
            await unitOfWork.SaveChangesAsync(token);

            source.Quantity -= request.Quantity;
            if (!newSource) balances.Update(source);
            if (destination is null)
            {
                destination = new StockBalance { ProductId = product.Id, StockLocationId = request.ToLocationId, Quantity = destinationQuantity };
                await balances.AddAsync(destination, token);
            }
            else { destination.Quantity = destinationQuantity; balances.Update(destination); }
            await unitOfWork.Repository<StockTransferLine>().AddAsync(new StockTransferLine
            {
                StockTransferId = transfer.Id,
                LineNumber = 1,
                ProductId = product.Id,
                Quantity = request.Quantity
            }, token);
            await unitOfWork.Repository<StockMovement>().AddRangeAsync(
            [
                new StockMovement { ProductId = product.Id, StockLocationId = request.FromLocationId, MovementType = "TransferOut", QuantityOut = request.Quantity, BalanceAfter = source.Quantity, ReferenceType = "Transfer", ReferenceId = transfer.Id, ReferenceNumber = number, Note = request.Note },
                new StockMovement { ProductId = product.Id, StockLocationId = request.ToLocationId, MovementType = "TransferIn", QuantityIn = request.Quantity, BalanceAfter = destinationQuantity, ReferenceType = "Transfer", ReferenceId = transfer.Id, ReferenceNumber = number, Note = request.Note }
            ], token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}
