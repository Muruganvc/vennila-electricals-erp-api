namespace ERP.Application.Features.Inventory;

public sealed class StockMovementsHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<StockMovementsQuery, OperationResult<PageResult<StockMovementRecord>>>
{
    /// <summary>Returns a page of stock movements, optionally limited to a product.</summary>
    public async Task<OperationResult<PageResult<StockMovementRecord>>> Handle(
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
            return OperationResult<PageResult<StockMovementRecord>>.Success(
                new PageResult<StockMovementRecord>(pageRows.Select(ToRecord).ToArray(), totalCount, page, pageSize));
        }

        var movements = await movementsQuery
            .OrderByDescending(item => item.OccurredAt).ToListAsync(cancellationToken);
        var productIds = movements.Select(item => item.ProductId).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, string>()
            : await unitOfWork.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ProductName, cancellationToken);
        var items = movements.Select(item => new StockMovementRecord(
            item.Id,
            item.ProductId,
            products.GetValueOrDefault(item.ProductId, string.Empty),
            DisplayMovementType(item.MovementType),
            item.QuantityIn,
            item.QuantityOut,
            item.BalanceAfter,
            item.ReferenceNumber ?? item.ReferenceType ?? string.Empty,
            item.OccurredAt,
            item.Note)).ToList();
        items = StockPageBuilder.FilterSort(items, request.Page);
        return OperationResult<PageResult<StockMovementRecord>>.Success(
            StockPageBuilder.Paginate(items, request.Page));
    }

    private static StockMovementRecord ToRecord(StockMovementRow row) =>
        new(row.Id, row.ProductId, row.ProductName, DisplayMovementType(row.MovementType),
            row.QuantityIn, row.QuantityOut, row.BalanceAfter, row.Reference, row.OccurredAt, row.Note);

    private static string DisplayMovementType(string movementType) => movementType switch
    {
        "TransferIn" => "Transfer In",
        "TransferOut" => "Transfer Out",
        _ => movementType
    };
}
