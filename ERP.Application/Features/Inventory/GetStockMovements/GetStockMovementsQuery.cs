using ERP.Application.Abstractions.Persistence;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Inventory;

public sealed record StockMovementsQuery(PageQuery Page, long? ProductId) : IRequest<PageResult<Dictionary<string, object?>>>;

public sealed class StockMovementsHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<StockMovementsQuery, PageResult<Dictionary<string, object?>>>
{
    public async Task<PageResult<Dictionary<string, object?>>> Handle(StockMovementsQuery request, CancellationToken cancellationToken)
    {
        var movements = await unitOfWork.Repository<StockMovement>().Query()
            .Where(item => request.ProductId == null || item.ProductId == request.ProductId)
            .OrderByDescending(item => item.OccurredAt).ToListAsync(cancellationToken);
        var products = await unitOfWork.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, item => item.ProductName, cancellationToken);
        var items = movements.Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = item.Id, ["productId"] = item.ProductId,
            ["productName"] = products.GetValueOrDefault(item.ProductId, string.Empty),
            ["movementType"] = item.MovementType switch { "TransferIn" => "Transfer In", "TransferOut" => "Transfer Out", _ => item.MovementType },
            ["quantityIn"] = item.QuantityIn, ["quantityOut"] = item.QuantityOut, ["balanceAfter"] = item.BalanceAfter,
            ["reference"] = item.ReferenceNumber ?? item.ReferenceType ?? string.Empty,
            ["occurredAt"] = item.OccurredAt, ["note"] = item.Note
        }).ToList();
        items = StockPageBuilder.FilterSort(items, request.Page);
        return StockPageBuilder.Paginate(items, request.Page);
    }
}
