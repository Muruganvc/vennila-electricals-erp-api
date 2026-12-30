using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Commerce;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Reporting;

public sealed record RunReportQuery(string Key, DateOnly From, DateOnly To) : IRequest<OperationResult<ReportResult>>;
public sealed record ReportResult(DateTimeOffset GeneratedAt, IReadOnlyList<Dictionary<string, object?>> Rows, IReadOnlyDictionary<string, decimal> Totals);
public sealed record DashboardSummaryQuery : IRequest<OperationResult<Dictionary<string, object?>>>;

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

public sealed class RunReportHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RunReportQuery, OperationResult<ReportResult>>
{
    public async Task<OperationResult<ReportResult>> Handle(RunReportQuery request, CancellationToken cancellationToken)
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
        return OperationResult<ReportResult>.Success(new ReportResult(DateTimeOffset.UtcNow, rows, totals));
    }

    private static async Task<List<Dictionary<string, object?>>> SalesRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoices = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var customerIds = invoices.Where(item => item.CustomerId.HasValue).Select(item => item.CustomerId!.Value).Distinct().ToArray();
        var customers = customerIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paid = await uow.Repository<CustomerPaymentAllocation>().Query()
            .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query()
            .Where(item => invoiceIds.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var linesByInvoice = lines.GroupBy(item => item.SalesInvoiceId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var productIds = lines.Where(item => item.ProductId.HasValue).Select(item => item.ProductId!.Value).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, Product>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, token);
        var categoryIds = products.Values.Select(item => item.CategoryId).Distinct().ToArray();
        var brandIds = products.Values.Where(item => item.BrandId.HasValue).Select(item => item.BrandId!.Value).Distinct().ToArray();
        var categories = categoryIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var brands = brandIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Brand>().Query().Where(item => brandIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return invoices.Select(invoice =>
        {
            var invoiceLines = linesByInvoice.GetValueOrDefault(invoice.Id, []);
            var firstProduct = invoiceLines.FirstOrDefault() is { ProductId: { } productId } && products.TryGetValue(productId, out var product) ? product : null;
            var paidAmount = paid.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["invoiceDate"] = invoice.InvoiceDate,
                ["customerName"] = invoice.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
                ["categoryName"] = firstProduct is null ? string.Empty : categories.GetValueOrDefault(firstProduct.CategoryId, string.Empty),
                ["brandName"] = firstProduct?.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                ["gstAmount"] = invoice.TaxAmount,
                ["amount"] = invoice.TotalAmount - invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paidAmount, invoice.TotalAmount)
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> PurchaseRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoices = await uow.Repository<PurchaseInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var supplierIds = invoices.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = supplierIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paid = await uow.Repository<SupplierPaymentAllocation>().Query()
            .Where(item => invoiceIds.Contains(item.PurchaseInvoiceId))
            .GroupBy(item => item.PurchaseInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        return invoices.Select(invoice =>
        {
            var paidAmount = paid.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["invoiceDate"] = invoice.InvoiceDate,
                ["supplierName"] = suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                ["totalAmount"] = invoice.TotalAmount,
                ["paidAmount"] = paidAmount,
                ["balanceAmount"] = invoice.TotalAmount - paidAmount,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paidAmount, invoice.TotalAmount)
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> ProductSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoiceIds = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => invoiceIds.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var productIds = lines.Where(item => item.ProductId.HasValue).Select(item => item.ProductId!.Value).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, Product>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, token);
        return lines.GroupBy(item => (item.ProductId, CustomName: item.ProductId is null ? item.ProductNameSnapshot : null)).Select(group =>
        {
            var product = group.Key.ProductId is { } productId ? products.GetValueOrDefault(productId) : null;
            var revenue = group.Sum(item => item.LineTotal);
            var cost = group.Sum(item => item.Quantity * (product?.PurchasePrice ?? 0m));
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["productCode"] = product?.ProductCode ?? string.Empty,
                ["productName"] = product?.ProductName ?? group.Key.CustomName ?? string.Empty,
                ["quantitySold"] = group.Sum(item => item.Quantity),
                ["revenue"] = revenue,
                ["grossProfit"] = product is null ? null : revenue - cost
            };
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> CategorySales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var productIds = lines.Where(item => item.ProductId.HasValue).Select(item => item.ProductId!.Value).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, Product>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, token);
        var categoryIds = products.Values.Select(item => item.CategoryId).Distinct().ToArray();
        var categories = categoryIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return lines.Where(line => line.ProductId.HasValue && products.ContainsKey(line.ProductId.Value))
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].CategoryId).Select(group => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["categoryName"] = categories.GetValueOrDefault(group.Key, string.Empty),
                ["invoiceCount"] = group.Select(item => item.SalesInvoiceId).Distinct().Count(),
                ["quantitySold"] = group.Sum(item => item.Quantity),
                ["revenue"] = group.Sum(item => item.LineTotal)
            }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> BrandSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var productIds = lines.Where(item => item.ProductId.HasValue).Select(item => item.ProductId!.Value).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, Product>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, token);
        var brandIds = products.Values.Where(item => item.BrandId.HasValue).Select(item => item.BrandId!.Value).Distinct().ToArray();
        var brands = brandIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Brand>().Query().Where(item => brandIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return lines.Where(line => line.ProductId.HasValue && products.TryGetValue(line.ProductId.Value, out var product) && product.BrandId.HasValue)
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].BrandId!.Value).Select(group => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["brandName"] = brands.GetValueOrDefault(group.Key, string.Empty),
                ["invoiceCount"] = group.Select(item => item.SalesInvoiceId).Distinct().Count(),
                ["quantitySold"] = group.Sum(item => item.Quantity),
                ["revenue"] = group.Sum(item => item.LineTotal)
            }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> StockRows(IUnitOfWork uow, bool onlyLow, CancellationToken token)
    {
        var products = await uow.Repository<Product>().Query().Where(item => item.IsActive).ToListAsync(token);
        var productIds = products.Select(item => item.Id).ToArray();
        var balances = await uow.Repository<StockBalance>().Query().Where(item => productIds.Contains(item.ProductId))
            .GroupBy(item => item.ProductId)
            .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
            .ToDictionaryAsync(item => item.ProductId, item => item.Quantity, token);
        var categoryIds = products.Select(item => item.CategoryId).Distinct().ToArray();
        var brandIds = products.Where(item => item.BrandId.HasValue).Select(item => item.BrandId!.Value).Distinct().ToArray();
        var categories = categoryIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var brands = brandIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Brand>().Query().Where(item => brandIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        return products.Select(product =>
        {
            var quantity = balances.GetValueOrDefault(product.Id, product.OpeningStock);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = product.Id,
                ["productId"] = product.Id,
                ["productCode"] = product.ProductCode,
                ["productName"] = product.ProductName,
                ["categoryName"] = categories.GetValueOrDefault(product.CategoryId, string.Empty),
                ["brandName"] = product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                ["currentStock"] = quantity,
                ["minimumStock"] = product.MinimumStock,
                ["stockValue"] = quantity * product.PurchasePrice
            };
        }).Where(row => !onlyLow || (decimal)row["currentStock"]! > 0 && (decimal)row["currentStock"]! <= (decimal)row["minimumStock"]!).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> MovementRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var from = new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(request.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var movements = await uow.Repository<StockMovement>().Query().Where(item => item.OccurredAt >= from && item.OccurredAt < to).ToListAsync(token);
        var productIds = movements.Select(item => item.ProductId).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ProductName, token);
        return movements.Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = item.Id,
            ["occurredAt"] = item.OccurredAt,
            ["productName"] = products.GetValueOrDefault(item.ProductId, string.Empty),
            ["movementType"] = item.MovementType,
            ["quantityIn"] = item.QuantityIn,
            ["quantityOut"] = item.QuantityOut,
            ["balanceAfter"] = item.BalanceAfter,
            ["reference"] = item.ReferenceNumber ?? string.Empty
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
                ["period"] = month.ToString("yyyy-MM"),
                ["sales"] = s,
                ["salesReturns"] = sr,
                ["purchases"] = p,
                ["purchaseReturns"] = pr,
                ["expenses"] = 0m,
                ["grossProfit"] = s - sr - p + pr,
                ["netProfit"] = s - sr - p + pr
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
                ["hsnCode"] = group.Key,
                ["taxableValue"] = taxable,
                ["cgst"] = tax / 2m,
                ["sgst"] = tax / 2m,
                ["igst"] = 0m,
                ["totalTax"] = tax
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
                ["partyName"] = item["customerName"],
                ["invoiceNumber"] = item["invoiceNumber"],
                ["invoiceDate"] = item["invoiceDate"],
                ["dueDate"] = item["invoiceDate"],
                ["totalAmount"] = item["totalAmount"],
                ["paidAmount"] = item["paidAmount"],
                ["balanceAmount"] = item["balanceAmount"]
            }).ToList();
            return result;
        }
        var purchases = await InvoiceListHandler.PurchaseRecords(uow, token);
        return purchases.Where(item => Convert.ToDecimal(item["balanceAmount"]) > 0).Select(item => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["partyName"] = item["supplierName"],
            ["invoiceNumber"] = item["invoiceNumber"],
            ["invoiceDate"] = item["invoiceDate"],
            ["dueDate"] = item["invoiceDate"],
            ["totalAmount"] = item["totalAmount"],
            ["paidAmount"] = item["paidAmount"],
            ["balanceAmount"] = item["balanceAmount"]
        }).ToList();
    }
}

public sealed class DashboardSummaryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<DashboardSummaryQuery, OperationResult<Dictionary<string, object?>>>
{
    public async Task<OperationResult<Dictionary<string, object?>>> Handle(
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
        var recentSales = recentSalesRows.Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["reference"] = item.InvoiceNumber,
            ["partyName"] = item.CustomerName,
            ["date"] = item.InvoiceDate,
            ["amount"] = item.TotalAmount,
            ["status"] = item.Status
        }).ToArray();
        var recentPurchases = recentPurchaseRows.Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["reference"] = item.InvoiceNumber,
            ["partyName"] = item.SupplierName,
            ["date"] = item.InvoiceDate,
            ["amount"] = item.TotalAmount,
            ["status"] = item.Status
        }).ToArray();
        var topProducts = topProductSales.Select(group =>
        {
            var product = group.ProductId is { } productId ? productById.GetValueOrDefault(productId) : null;
            return new Dictionary<string, object?>
            {
                ["id"] = group.ProductId,
                ["productName"] = product?.ProductName ?? group.ProductName ?? string.Empty,
                ["productCode"] = product?.ProductCode ?? string.Empty,
                ["quantitySold"] = group.QuantitySold,
                ["revenue"] = group.Revenue
            };
        }).ToArray();
        var labels = Enumerable.Range(0, 6).Select(offset => monthStart.AddMonths(offset - 5)).ToArray();
        var chartSales = labels.Select(month => sales
            .Where(item => item.Key.Year == month.Year && item.Key.Month == month.Month)
            .Sum(item => item.Value)).ToArray();
        var chartPurchases = labels.Select(month => purchases
            .Where(item => item.Key.Year == month.Year && item.Key.Month == month.Month)
            .Sum(item => item.Value)).ToArray();
        return OperationResult<Dictionary<string, object?>>.Success(new Dictionary<string, object?>
        {
            ["totalProducts"] = products.Count,
            ["totalCategories"] = categories,
            ["totalStockValue"] = stockByActiveProduct.Sum(item => item.Quantity * item.Product.PurchasePrice),
            ["todaysSales"] = sales.GetValueOrDefault(today),
            ["todaysPurchases"] = purchases.GetValueOrDefault(today),
            ["monthlySales"] = sales.Where(item => item.Key >= monthStart).Sum(item => item.Value),
            ["monthlyPurchases"] = purchases.Where(item => item.Key >= monthStart).Sum(item => item.Value),
            ["lowStockProducts"] = stockByActiveProduct.Count(item => item.Quantity > 0 && item.Quantity <= item.Product.MinimumStock),
            ["outOfStockProducts"] = stockByActiveProduct.Count(item => item.Quantity <= 0),
            ["salesPurchases"] = new { labels = labels.Select(item => item.ToString("MMM yyyy")).ToArray(), sales = chartSales, purchases = chartPurchases },
            ["recentSales"] = recentSales,
            ["recentPurchases"] = recentPurchases,
            ["topSellingProducts"] = topProducts
        });
    }
}
