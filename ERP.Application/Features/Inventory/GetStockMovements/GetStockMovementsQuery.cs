using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Inventory;

public sealed record StockMovementsQuery(PageQuery Page, long? ProductId)
    : IRequest<OperationResult<PageResult<Dictionary<string, object?>>>>;

internal sealed record StockMovementRow(
    long Id,
    long ProductId,
    string ProductName,
    string MovementType,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal BalanceAfter,
    string Reference,
    DateTimeOffset OccurredAt,
    string? Note);

public sealed class StockMovementsHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<StockMovementsQuery, OperationResult<PageResult<Dictionary<string, object?>>>>
{
    public async Task<OperationResult<PageResult<Dictionary<string, object?>>>> Handle(
        StockMovementsQuery request, CancellationToken cancellationToken)
    {
        var movementsQuery = unitOfWork.Repository<StockMovement>().Query()
            .Where(item => request.ProductId == null || item.ProductId == request.ProductId);
        var page = Math.Max(1, request.Page.Page);
        var pageSize = Math.Clamp(request.Page.PageSize, 1, 200);
        var hasClientFilters = !string.IsNullOrWhiteSpace(request.Page.Search)
            || request.Page.Filters is { Count: > 0 }
            || !string.IsNullOrWhiteSpace(request.Page.SortBy);
        if (!hasClientFilters)
        {
            var totalCount = await movementsQuery.CountAsync(cancellationToken);
            var pageRows = await (
                from movement in movementsQuery
                join product in unitOfWork.Repository<Product>().Query()
                    on movement.ProductId equals product.Id into matchingProducts
                from product in matchingProducts.DefaultIfEmpty()
                orderby movement.OccurredAt descending, movement.Id descending
                select new StockMovementRow(
                    movement.Id,
                    movement.ProductId,
                    product == null ? string.Empty : product.ProductName,
                    movement.MovementType,
                    movement.QuantityIn,
                    movement.QuantityOut,
                    movement.BalanceAfter,
                    movement.ReferenceNumber ?? movement.ReferenceType ?? string.Empty,
                    movement.OccurredAt,
                    movement.Note))
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);
            return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
                new PageResult<Dictionary<string, object?>>(pageRows.Select(ToRecord).ToArray(), totalCount, page, pageSize));
        }

        var movements = await movementsQuery
            .OrderByDescending(item => item.OccurredAt).ToListAsync(cancellationToken);
        var productIds = movements.Select(item => item.ProductId).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, string>()
            : await unitOfWork.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ProductName, cancellationToken);
        var items = movements.Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = item.Id,
            ["productId"] = item.ProductId,
            ["productName"] = products.GetValueOrDefault(item.ProductId, string.Empty),
            ["movementType"] = item.MovementType switch { "TransferIn" => "Transfer In", "TransferOut" => "Transfer Out", _ => item.MovementType },
            ["quantityIn"] = item.QuantityIn,
            ["quantityOut"] = item.QuantityOut,
            ["balanceAfter"] = item.BalanceAfter,
            ["reference"] = item.ReferenceNumber ?? item.ReferenceType ?? string.Empty,
            ["occurredAt"] = item.OccurredAt,
            ["note"] = item.Note
        }).ToList();
        items = StockPageBuilder.FilterSort(items, request.Page);
        return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
            StockPageBuilder.Paginate(items, request.Page));
    }

    private static Dictionary<string, object?> ToRecord(StockMovementRow row)
    {
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = row.Id,
            ["productId"] = row.ProductId,
            ["productName"] = row.ProductName,
            ["movementType"] = row.MovementType switch
            {
                "TransferIn" => "Transfer In",
                "TransferOut" => "Transfer Out",
                _ => row.MovementType
            },
            ["quantityIn"] = row.QuantityIn,
            ["quantityOut"] = row.QuantityOut,
            ["balanceAfter"] = row.BalanceAfter,
            ["reference"] = row.Reference,
            ["occurredAt"] = row.OccurredAt,
            ["note"] = row.Note
        };
    }
}
