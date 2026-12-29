using ERP.Application.Abstractions.Persistence;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Inventory;

public sealed record CurrentStockQuery(PageQuery Page, string? Alert, long? ProductId) : IRequest<PageResult<Dictionary<string, object?>>>;

public sealed class CurrentStockHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CurrentStockQuery, PageResult<Dictionary<string, object?>>>
{
    public async Task<PageResult<Dictionary<string, object?>>> Handle(CurrentStockQuery request, CancellationToken cancellationToken)
    {
        var products = await unitOfWork.Repository<Product>().Query().Where(item => item.IsActive).ToListAsync(cancellationToken);
        var categories = await unitOfWork.Repository<Category>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var units = await unitOfWork.Repository<ERP.Domain.Entities.Unit>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var balances = await unitOfWork.Repository<StockBalance>().Query().ToListAsync(cancellationToken);
        var items = products.Select(product =>
        {
            var productBalances = balances.Where(balance => balance.ProductId == product.Id).ToArray();
            var current = productBalances.Length == 0 ? product.OpeningStock : productBalances.Sum(balance => balance.Quantity);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["productId"] = product.Id, ["productCode"] = product.ProductCode,
                ["productName"] = product.ProductName, ["categoryName"] = categories.GetValueOrDefault(product.CategoryId, string.Empty),
                ["unitName"] = units.GetValueOrDefault(product.UnitId, string.Empty), ["currentStock"] = current,
                ["minimumStock"] = product.MinimumStock, ["maximumStock"] = product.MaximumStock,
                ["stockValue"] = current * product.PurchasePrice
            };
        }).ToList();
        items = request.Alert?.ToLowerInvariant() switch
        {
            "low" => items.Where(item => (decimal)item["currentStock"]! > 0 && (decimal)item["currentStock"]! <= (decimal)item["minimumStock"]!).ToList(),
            "maximum" => items.Where(item => item["maximumStock"] is decimal maximum && (decimal)item["currentStock"]! >= maximum).ToList(),
            "out-of-stock" => items.Where(item => (decimal)item["currentStock"]! <= 0).ToList(),
            _ => items
        };
        if (request.ProductId is long productId)
            items = items.Where(item => Convert.ToInt64(item["productId"]) == productId).ToList();
        items = StockPageBuilder.FilterSort(items, request.Page);
        return StockPageBuilder.Paginate(items, request.Page);
    }
}
