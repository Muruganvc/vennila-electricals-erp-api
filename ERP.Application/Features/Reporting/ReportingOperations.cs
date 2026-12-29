using ERP.Application.Abstractions.Persistence;
using ERP.Application.Features.Commerce;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Reporting;

public sealed record RunReportQuery(string Key, DateOnly From, DateOnly To) : IRequest<ReportResult>;
public sealed record ReportResult(DateTimeOffset GeneratedAt, IReadOnlyList<Dictionary<string, object?>> Rows, IReadOnlyDictionary<string, decimal> Totals);
public sealed record DashboardSummaryQuery : IRequest<Dictionary<string, object?>>;

public sealed class RunReportValidator : AbstractValidator<RunReportQuery>
{
    private static readonly HashSet<string> SupportedReports = new(StringComparer.OrdinalIgnoreCase)
    {
        "daily-sales", "weekly-sales", "monthly-sales", "yearly-sales", "daily-purchases", "monthly-purchases",
        "sales", "purchases", "product-sales", "category-sales", "brand-sales", "stock", "low-stock",
        "stock-movement", "profit-and-loss", "gst", "supplier-outstanding", "customer-outstanding"
    };

    public RunReportValidator()
    {
        RuleFor(query => query.Key).Must(SupportedReports.Contains).WithMessage("The requested report is not supported.");
        RuleFor(query => query.To).Must((query, to) => to >= query.From).WithMessage("The end date must be on or after the start date.");
    }
}

public sealed class RunReportHandler(IUnitOfWork unitOfWork) : IRequestHandler<RunReportQuery, ReportResult>
{
    public async Task<ReportResult> Handle(RunReportQuery request, CancellationToken cancellationToken)
    {
        var key = request.Key.ToLowerInvariant();
        var rows = key switch
        {
            "daily-sales" or "weekly-sales" or "monthly-sales" or "yearly-sales" or "sales" => await SalesRows(unitOfWork, request, cancellationToken),
            "daily-purchases" or "monthly-purchases" or "purchases" => await PurchaseRows(unitOfWork, request, cancellationToken),
            "product-sales" => await ProductSales(unitOfWork, request, cancellationToken),
            "category-sales" => await CategorySales(unitOfWork, request, cancellationToken),
            "brand-sales" => await BrandSales(unitOfWork, request, cancellationToken),
            "stock" or "low-stock" => await StockRows(unitOfWork, key == "low-stock", cancellationToken),
            "stock-movement" => await MovementRows(unitOfWork, request, cancellationToken),
            "profit-and-loss" => await ProfitAndLoss(unitOfWork, request, cancellationToken),
            "gst" => await GstRows(unitOfWork, request, cancellationToken),
            "supplier-outstanding" => await OutstandingRows(unitOfWork, false, cancellationToken),
            "customer-outstanding" => await OutstandingRows(unitOfWork, true, cancellationToken),
            _ => []
        };
        var totals = rows.SelectMany(row => row)
            .Where(pair => !pair.Key.EndsWith("Id", StringComparison.OrdinalIgnoreCase)
                && (pair.Value is decimal or int or long))
            .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(pair => Convert.ToDecimal(pair.Value, System.Globalization.CultureInfo.InvariantCulture)), StringComparer.OrdinalIgnoreCase);
        return new ReportResult(DateTimeOffset.UtcNow, rows, totals);
    }

    private static async Task<List<Dictionary<string, object?>>> SalesRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoices = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var customers = await uow.Repository<Customer>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paid = await uow.Repository<CustomerPaymentAllocation>().Query().ToListAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().ToListAsync(token);
        var products = await uow.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, token);
        var categories = await uow.Repository<Category>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var brands = await uow.Repository<Brand>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return invoices.Select(invoice =>
        {
            var invoiceLines = lines.Where(line => line.SalesInvoiceId == invoice.Id).ToArray();
            var firstProduct = invoiceLines.FirstOrDefault() is { ProductId: { } productId } && products.TryGetValue(productId, out var product) ? product : null;
            var paidAmount = paid.Where(item => item.SalesInvoiceId == invoice.Id).Sum(item => item.Amount);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id, ["invoiceNumber"] = invoice.InvoiceNumber,
                ["invoiceDate"] = invoice.InvoiceDate,
                ["customerName"] = invoice.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
                ["categoryName"] = firstProduct is null ? string.Empty : categories.GetValueOrDefault(firstProduct.CategoryId, string.Empty),
                ["brandName"] = firstProduct?.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                ["gstAmount"] = invoice.TaxAmount, ["amount"] = invoice.TotalAmount - invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paidAmount, invoice.TotalAmount)
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> PurchaseRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoices = await uow.Repository<PurchaseInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var suppliers = await uow.Repository<Supplier>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paid = await uow.Repository<SupplierPaymentAllocation>().Query().ToListAsync(token);
        return invoices.Select(invoice =>
        {
            var paidAmount = paid.Where(item => item.PurchaseInvoiceId == invoice.Id).Sum(item => item.Amount);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id, ["invoiceNumber"] = invoice.InvoiceNumber,
                ["invoiceDate"] = invoice.InvoiceDate, ["supplierName"] = suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                ["totalAmount"] = invoice.TotalAmount, ["paidAmount"] = paidAmount,
                ["balanceAmount"] = invoice.TotalAmount - paidAmount,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paidAmount, invoice.TotalAmount)
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> ProductSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoiceIds = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => invoiceIds.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var products = await uow.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, token);
        return lines.GroupBy(item => (item.ProductId, CustomName: item.ProductId is null ? item.ProductNameSnapshot : null)).Select(group =>
        {
            var product = group.Key.ProductId is { } productId ? products.GetValueOrDefault(productId) : null;
            var revenue = group.Sum(item => item.LineTotal);
            var cost = group.Sum(item => item.Quantity * (product?.PurchasePrice ?? 0m));
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["productCode"] = product?.ProductCode ?? string.Empty, ["productName"] = product?.ProductName ?? group.Key.CustomName ?? string.Empty,
                ["quantitySold"] = group.Sum(item => item.Quantity), ["revenue"] = revenue,
                ["grossProfit"] = product is null ? null : revenue - cost
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> CategorySales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var products = await uow.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, token);
        var categories = await uow.Repository<Category>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return lines.Where(line => line.ProductId.HasValue && products.ContainsKey(line.ProductId.Value))
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].CategoryId).Select(group => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["categoryName"] = categories.GetValueOrDefault(group.Key, string.Empty),
            ["invoiceCount"] = group.Select(item => item.SalesInvoiceId).Distinct().Count(),
            ["quantitySold"] = group.Sum(item => item.Quantity), ["revenue"] = group.Sum(item => item.LineTotal)
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> BrandSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var products = await uow.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, token);
        var brands = await uow.Repository<Brand>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return lines.Where(line => line.ProductId.HasValue && products.TryGetValue(line.ProductId.Value, out var product) && product.BrandId.HasValue)
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].BrandId!.Value).Select(group => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["brandName"] = brands.GetValueOrDefault(group.Key, string.Empty),
                ["invoiceCount"] = group.Select(item => item.SalesInvoiceId).Distinct().Count(),
                ["quantitySold"] = group.Sum(item => item.Quantity), ["revenue"] = group.Sum(item => item.LineTotal)
            }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> StockRows(IUnitOfWork uow, bool onlyLow, CancellationToken token)
    {
        var products = await uow.Repository<Product>().Query().Where(item => item.IsActive).ToListAsync(token);
        var balances = await uow.Repository<StockBalance>().Query().ToListAsync(token);
        var categories = await uow.Repository<Category>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var brands = await uow.Repository<Brand>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return products.Select(product =>
        {
            var productBalances = balances.Where(item => item.ProductId == product.Id).ToArray();
            var quantity = productBalances.Length == 0 ? product.OpeningStock : productBalances.Sum(item => item.Quantity);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = product.Id, ["productId"] = product.Id, ["productCode"] = product.ProductCode,
                ["productName"] = product.ProductName, ["categoryName"] = categories.GetValueOrDefault(product.CategoryId, string.Empty),
                ["brandName"] = product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                ["currentStock"] = quantity, ["minimumStock"] = product.MinimumStock,
                ["stockValue"] = quantity * product.PurchasePrice
            };
        }).Where(row => !onlyLow || (decimal)row["currentStock"]! > 0 && (decimal)row["currentStock"]! <= (decimal)row["minimumStock"]!).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> MovementRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var from = new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(request.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var movements = await uow.Repository<StockMovement>().Query().Where(item => item.OccurredAt >= from && item.OccurredAt < to).ToListAsync(token);
        var products = await uow.Repository<Product>().Query().ToDictionaryAsync(item => item.Id, item => item.ProductName, token);
        return movements.Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = item.Id, ["occurredAt"] = item.OccurredAt,
            ["productName"] = products.GetValueOrDefault(item.ProductId, string.Empty), ["movementType"] = item.MovementType,
            ["quantityIn"] = item.QuantityIn, ["quantityOut"] = item.QuantityOut,
            ["balanceAfter"] = item.BalanceAfter, ["reference"] = item.ReferenceNumber ?? string.Empty
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> ProfitAndLoss(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var sales = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var purchases = await uow.Repository<PurchaseInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var salesReturns = await uow.Repository<SalesReturn>().Query().Where(item => item.ReturnDate >= request.From && item.ReturnDate <= request.To).ToListAsync(token);
        var purchaseReturns = await uow.Repository<PurchaseReturn>().Query().Where(item => item.ReturnDate >= request.From && item.ReturnDate <= request.To).ToListAsync(token);
        var months = sales.Select(item => new DateOnly(item.InvoiceDate.Year, item.InvoiceDate.Month, 1))
            .Concat(purchases.Select(item => new DateOnly(item.InvoiceDate.Year, item.InvoiceDate.Month, 1)))
            .Concat(salesReturns.Select(item => new DateOnly(item.ReturnDate.Year, item.ReturnDate.Month, 1)))
            .Concat(purchaseReturns.Select(item => new DateOnly(item.ReturnDate.Year, item.ReturnDate.Month, 1))).Distinct().Order().ToArray();
        return months.Select(month =>
        {
            var s = sales.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount);
            var p = purchases.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount);
            var sr = salesReturns.Where(item => item.ReturnDate.Year == month.Year && item.ReturnDate.Month == month.Month).Sum(item => item.TotalAmount);
            var pr = purchaseReturns.Where(item => item.ReturnDate.Year == month.Year && item.ReturnDate.Month == month.Month).Sum(item => item.TotalAmount);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["period"] = month.ToString("yyyy-MM"), ["sales"] = s, ["salesReturns"] = sr,
                ["purchases"] = p, ["purchaseReturns"] = pr, ["expenses"] = 0m,
                ["grossProfit"] = s - sr - p + pr, ["netProfit"] = s - sr - p + pr
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> GstRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        return lines.GroupBy(item => item.HsnCodeSnapshot ?? string.Empty).Select(group =>
        {
            var taxable = group.Sum(item => item.Quantity * item.SellingPrice - item.DiscountAmount);
            var tax = group.Sum(item => item.TaxAmount);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["hsnCode"] = group.Key, ["taxableValue"] = taxable,
                ["cgst"] = tax / 2m, ["sgst"] = tax / 2m, ["igst"] = 0m, ["totalTax"] = tax
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> OutstandingRows(IUnitOfWork uow, bool customer, CancellationToken token)
    {
        if (customer)
        {
            var invoices = await InvoiceListHandler.SalesRecords(uow, token);
            var result = invoices.Where(item => Convert.ToDecimal(item["balanceAmount"]) > 0).Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["partyName"] = item["customerName"], ["invoiceNumber"] = item["invoiceNumber"], ["invoiceDate"] = item["invoiceDate"],
                ["dueDate"] = item["invoiceDate"], ["totalAmount"] = item["totalAmount"], ["paidAmount"] = item["paidAmount"], ["balanceAmount"] = item["balanceAmount"]
            }).ToList();
            return result;
        }
        var purchases = await InvoiceListHandler.PurchaseRecords(uow, token);
        return purchases.Where(item => Convert.ToDecimal(item["balanceAmount"]) > 0).Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["partyName"] = item["supplierName"], ["invoiceNumber"] = item["invoiceNumber"], ["invoiceDate"] = item["invoiceDate"],
            ["dueDate"] = item["invoiceDate"], ["totalAmount"] = item["totalAmount"], ["paidAmount"] = item["paidAmount"], ["balanceAmount"] = item["balanceAmount"]
        }).ToList();
    }
}

public sealed class DashboardSummaryHandler(IUnitOfWork unitOfWork) : IRequestHandler<DashboardSummaryQuery, Dictionary<string, object?>>
{
    public async Task<Dictionary<string, object?>> Handle(DashboardSummaryQuery request, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var products = await unitOfWork.Repository<Product>().Query().Where(item => item.IsActive).ToListAsync(cancellationToken);
        var categories = await unitOfWork.Repository<Category>().Query().CountAsync(cancellationToken);
        var balances = await unitOfWork.Repository<StockBalance>().Query().ToListAsync(cancellationToken);
        var sales = await unitOfWork.Repository<SalesInvoice>().Query().Where(item => item.Status == "Posted").ToListAsync(cancellationToken);
        var purchases = await unitOfWork.Repository<PurchaseInvoice>().Query().Where(item => item.Status == "Posted").ToListAsync(cancellationToken);
        var productIds = products.Select(item => item.Id).ToHashSet();
        var stockByProduct = balances.Where(item => productIds.Contains(item.ProductId)).GroupBy(item => item.ProductId).ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));
        var lineRows = await unitOfWork.Repository<SalesInvoiceLine>().Query().ToListAsync(cancellationToken);
        var customers = await unitOfWork.Repository<Customer>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var suppliers = await unitOfWork.Repository<Supplier>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var recentSales = sales.OrderByDescending(item => item.InvoiceDate).Take(8).Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id, ["reference"] = item.InvoiceNumber,
            ["partyName"] = item.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
            ["date"] = item.InvoiceDate, ["amount"] = item.TotalAmount, ["status"] = item.Status
        }).ToArray();
        var recentPurchases = purchases.OrderByDescending(item => item.InvoiceDate).Take(8).Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id, ["reference"] = item.InvoiceNumber,
            ["partyName"] = suppliers.GetValueOrDefault(item.SupplierId, string.Empty),
            ["date"] = item.InvoiceDate, ["amount"] = item.TotalAmount, ["status"] = item.Status
        }).ToArray();
        var topProducts = lineRows.GroupBy(item => (item.ProductId, CustomName: item.ProductId is null ? item.ProductNameSnapshot : null)).Select(group =>
        {
            var product = group.Key.ProductId is { } productId ? products.FirstOrDefault(item => item.Id == productId) : null;
            return new Dictionary<string, object?>
            {
                ["id"] = group.Key.ProductId, ["productName"] = product?.ProductName ?? group.Key.CustomName ?? string.Empty,
                ["productCode"] = product?.ProductCode ?? string.Empty, ["quantitySold"] = group.Sum(item => item.Quantity),
                ["revenue"] = group.Sum(item => item.LineTotal)
            };
        }).OrderByDescending(item => (decimal)item["revenue"]!).Take(10).ToArray();
        var labels = Enumerable.Range(0, 6).Select(offset => monthStart.AddMonths(offset - 5)).ToArray();
        var chartSales = labels.Select(month => sales.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount)).ToArray();
        var chartPurchases = labels.Select(month => purchases.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount)).ToArray();
        return new Dictionary<string, object?>
        {
            ["totalProducts"] = products.Count, ["totalCategories"] = categories,
            ["totalStockValue"] = products.Sum(product => stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock) * product.PurchasePrice),
            ["todaysSales"] = sales.Where(item => item.InvoiceDate == today).Sum(item => item.TotalAmount),
            ["todaysPurchases"] = purchases.Where(item => item.InvoiceDate == today).Sum(item => item.TotalAmount),
            ["monthlySales"] = sales.Where(item => item.InvoiceDate >= monthStart).Sum(item => item.TotalAmount),
            ["monthlyPurchases"] = purchases.Where(item => item.InvoiceDate >= monthStart).Sum(item => item.TotalAmount),
            ["lowStockProducts"] = products.Count(product => stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock) > 0 && stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock) <= product.MinimumStock),
            ["outOfStockProducts"] = products.Count(product => stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock) <= 0),
            ["salesPurchases"] = new { labels = labels.Select(item => item.ToString("MMM yyyy")).ToArray(), sales = chartSales, purchases = chartPurchases },
            ["recentSales"] = recentSales, ["recentPurchases"] = recentPurchases,
            ["topSellingProducts"] = topProducts
        };
    }
}
