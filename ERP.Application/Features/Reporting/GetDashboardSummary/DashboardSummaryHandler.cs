namespace ERP.Application.Features.Reporting;

public sealed class DashboardSummaryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<DashboardSummaryQuery, OperationResult<DashboardSummary>>
{
    /// <summary>Builds the dashboard summary from current business activity.</summary>
    public async Task<OperationResult<DashboardSummary>> Handle(
        DashboardSummaryQuery request, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var firstChartMonth = monthStart.AddMonths(-5);
        var nextMonth = monthStart.AddMonths(1);
        var products = await unitOfWork.Repository<Product>().Query()
            .Where(item => item.IsActive)
            .Select(item => new
            {
                item.Id,
                item.ProductName,
                item.ProductCode,
                item.OpeningStock,
                item.MinimumStock,
                item.PurchasePrice
            })
            .ToListAsync(cancellationToken);
        var categories = await unitOfWork.Repository<Category>().Query().CountAsync(cancellationToken);
        var stockByProduct = await unitOfWork.Repository<StockBalance>().Query()
            .GroupBy(item => item.ProductId)
            .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
            .ToDictionaryAsync(item => item.ProductId, item => item.Quantity, cancellationToken);
        var sales = await unitOfWork.Repository<SalesInvoice>().Query()
            .Where(item => item.Status == "Posted" && item.InvoiceDate >= firstChartMonth && item.InvoiceDate < nextMonth)
            .GroupBy(item => item.InvoiceDate)
            .Select(group => new { Date = group.Key, Total = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.Date, item => item.Total, cancellationToken);
        var purchases = await unitOfWork.Repository<PurchaseInvoice>().Query()
            .Where(item => item.Status == "Posted" && item.InvoiceDate >= firstChartMonth && item.InvoiceDate < nextMonth)
            .GroupBy(item => item.InvoiceDate)
            .Select(group => new { Date = group.Key, Total = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.Date, item => item.Total, cancellationToken);
        var recentSalesRows = await (
            from invoice in unitOfWork.Repository<SalesInvoice>().Query()
            where invoice.Status == "Posted"
            join customer in unitOfWork.Repository<Customer>().Query()
                on invoice.CustomerId equals (long?)customer.Id into matchingCustomers
            from customer in matchingCustomers.DefaultIfEmpty()
            orderby invoice.InvoiceDate descending, invoice.Id descending
            select new
            {
                invoice.Id,
                invoice.InvoiceNumber,
                CustomerName = customer == null ? "Walk-in" : customer.Name,
                invoice.InvoiceDate,
                invoice.TotalAmount,
                invoice.Status
            })
            .Take(8)
            .ToListAsync(cancellationToken);
        var recentPurchaseRows = await (
            from invoice in unitOfWork.Repository<PurchaseInvoice>().Query()
            where invoice.Status == "Posted"
            join supplier in unitOfWork.Repository<Supplier>().Query()
                on invoice.SupplierId equals supplier.Id
            orderby invoice.InvoiceDate descending, invoice.Id descending
            select new
            {
                invoice.Id,
                invoice.InvoiceNumber,
                SupplierName = supplier.Name,
                invoice.InvoiceDate,
                invoice.TotalAmount,
                invoice.Status
            })
            .Take(8)
            .ToListAsync(cancellationToken);
        var topProductSales = await unitOfWork.Repository<SalesInvoiceLine>().Query()
            .GroupBy(item => new
            {
                item.ProductId,
                ProductName = item.ProductId == null ? item.ProductNameSnapshot : null
            })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.ProductName,
                QuantitySold = group.Sum(item => item.Quantity),
                Revenue = group.Sum(item => item.LineTotal)
            })
            .OrderByDescending(item => item.Revenue)
            .Take(10)
            .ToListAsync(cancellationToken);
        var productById = products.ToDictionary(item => item.Id);
        var stockByActiveProduct = products.Select(product => new
        {
            Product = product,
            Quantity = stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock)
        }).ToArray();
        var recentSales = recentSalesRows.Select(item => new DashboardActivity(
            item.Id, item.InvoiceNumber, item.CustomerName, item.InvoiceDate, item.TotalAmount, item.Status)).ToArray();
        var recentPurchases = recentPurchaseRows.Select(item => new DashboardActivity(
            item.Id, item.InvoiceNumber, item.SupplierName, item.InvoiceDate, item.TotalAmount, item.Status)).ToArray();
        var topProducts = topProductSales.Select(group =>
        {
            var product = group.ProductId is { } productId ? productById.GetValueOrDefault(productId) : null;
            return new TopSellingProduct(
                group.ProductId,
                product?.ProductName ?? group.ProductName ?? string.Empty,
                product?.ProductCode ?? string.Empty,
                group.QuantitySold,
                group.Revenue);
        }).ToArray();
        var labels = Enumerable.Range(0, 6).Select(offset => monthStart.AddMonths(offset - 5)).ToArray();
        var chartSales = labels.Select(month => sales
            .Where(item => item.Key.Year == month.Year && item.Key.Month == month.Month)
            .Sum(item => item.Value)).ToArray();
        var chartPurchases = labels.Select(month => purchases
            .Where(item => item.Key.Year == month.Year && item.Key.Month == month.Month)
            .Sum(item => item.Value)).ToArray();
        return OperationResult<DashboardSummary>.Success(new DashboardSummary(
            products.Count,
            categories,
            stockByActiveProduct.Sum(item => item.Quantity * item.Product.PurchasePrice),
            sales.GetValueOrDefault(today),
            purchases.GetValueOrDefault(today),
            sales.Where(item => item.Key >= monthStart).Sum(item => item.Value),
            purchases.Where(item => item.Key >= monthStart).Sum(item => item.Value),
            stockByActiveProduct.Count(item => item.Quantity > 0 && item.Quantity <= item.Product.MinimumStock),
            stockByActiveProduct.Count(item => item.Quantity <= 0),
            new MonthlySalesPurchasesChart(
                labels.Select(item => item.ToString("MMM yyyy")).ToArray(),
                chartSales,
                chartPurchases),
            recentSales,
            recentPurchases,
            topProducts));
    }
}
