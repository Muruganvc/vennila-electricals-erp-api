using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Inventory;

public sealed record CurrentStockQuery(PageQuery Page, string? Alert, long? ProductId)
    : IRequest<OperationResult<PageResult<Dictionary<string, object?>>>>;

internal sealed record CurrentStockRow(
    long Id,
    string ProductCode,
    string ProductName,
    string CategoryName,
    string UnitName,
    decimal CurrentStock,
    decimal MinimumStock,
    decimal? MaximumStock,
    decimal PurchasePrice);

public sealed class CurrentStockHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CurrentStockQuery, OperationResult<PageResult<Dictionary<string, object?>>>>
{
    public async Task<OperationResult<PageResult<Dictionary<string, object?>>>> Handle(
        CurrentStockQuery request, CancellationToken cancellationToken)
    {
        var balancesByProduct = unitOfWork.Repository<StockBalance>().Query()
            .GroupBy(balance => balance.ProductId)
            .Select(group => new
            {
                ProductId = group.Key,
                Quantity = (decimal?)group.Sum(balance => balance.Quantity)
            });
        var stockRows =
            from product in unitOfWork.Repository<Product>().Query()
            where product.IsActive && (request.ProductId == null || product.Id == request.ProductId)
            join category in unitOfWork.Repository<Category>().Query()
                on product.CategoryId equals category.Id
            join unit in unitOfWork.Repository<ERP.Domain.Entities.Unit>().Query()
                on product.UnitId equals unit.Id
            join balance in balancesByProduct on product.Id equals balance.ProductId into productBalances
            from balance in productBalances.DefaultIfEmpty()
            orderby product.Id
            select new CurrentStockRow(
                product.Id,
                product.ProductCode,
                product.ProductName,
                category.Name,
                unit.Name,
                (balance == null ? (decimal?)null : balance.Quantity)
                    ?? (decimal?)product.OpeningStock
                    ?? 0m,
                (decimal?)product.MinimumStock ?? 0m,
                product.MaximumStock,
                (decimal?)product.PurchasePrice ?? 0m);
        var alert = request.Alert?.ToLowerInvariant();
        var hasClientFilters = !string.IsNullOrWhiteSpace(request.Page.Search)
            || request.Page.Filters is { Count: > 0 }
            || !string.IsNullOrWhiteSpace(request.Page.SortBy)
            || alert is "low" or "maximum" or "out-of-stock";
        var page = Math.Max(1, request.Page.Page);
        var pageSize = Math.Clamp(request.Page.PageSize, 1, 200);
        if (!hasClientFilters)
        {
            var totalCount = await stockRows.CountAsync(cancellationToken);
            var pageRows = await stockRows
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);
            return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
                new PageResult<Dictionary<string, object?>>(pageRows.Select(ToRecord).ToArray(), totalCount, page, pageSize));
        }

        var items = (await stockRows.ToListAsync(cancellationToken)).Select(ToRecord).ToList();
        items = alert switch
        {
            "low" => items.Where(item => (decimal)item["currentStock"]! > 0 && (decimal)item["currentStock"]! <= (decimal)item["minimumStock"]!).ToList(),
            "maximum" => items.Where(item => item["maximumStock"] is decimal maximum && (decimal)item["currentStock"]! >= maximum).ToList(),
            "out-of-stock" => items.Where(item => (decimal)item["currentStock"]! <= 0).ToList(),
            _ => items
        };
        items = StockPageBuilder.FilterSort(items, request.Page);
        return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
            StockPageBuilder.Paginate(items, request.Page));
    }

    private static Dictionary<string, object?> ToRecord(CurrentStockRow row)
    {
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["productId"] = row.Id,
            ["productCode"] = row.ProductCode,
            ["productName"] = row.ProductName,
            ["categoryName"] = row.CategoryName,
            ["unitName"] = row.UnitName,
            ["currentStock"] = row.CurrentStock,
            ["minimumStock"] = row.MinimumStock,
            ["maximumStock"] = row.MaximumStock,
            ["stockValue"] = row.CurrentStock * row.PurchasePrice
        };
    }
}
