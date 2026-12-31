namespace ERP.Application.Features.Reporting;

public sealed class RunReportHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RunReportQuery, OperationResult<ReportResult>>
{
    /// <summary>Runs the requested report for the specified date range.</summary>
    public async Task<OperationResult<ReportResult>> Handle(RunReportQuery request, CancellationToken cancellationToken)
    {
        var key = request.Key.ToLowerInvariant();
        List<ReportRow> rows = key switch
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
        var totals = rows.SelectMany(row => row.NumericValues)
            .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value), StringComparer.OrdinalIgnoreCase);
        return OperationResult<ReportResult>.Success(new ReportResult(DateTimeOffset.UtcNow, rows, totals));
    }

    private static async Task<List<ReportRow>> SalesRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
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
        return [.. invoices.Select(invoice =>
        {
            var invoiceLines = linesByInvoice.GetValueOrDefault(invoice.Id, []);
            var firstProduct = invoiceLines.FirstOrDefault() is { ProductId: { } productId } && products.TryGetValue(productId, out var product) ? product : null;
            var paidAmount = paid.GetValueOrDefault(invoice.Id);
            return (ReportRow)new SalesReportRow(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.InvoiceDate,
                invoice.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
                firstProduct is null ? string.Empty : categories.GetValueOrDefault(firstProduct.CategoryId, string.Empty),
                firstProduct?.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                invoice.TaxAmount,
                invoice.TotalAmount - invoice.TaxAmount,
                invoice.TotalAmount,
                InvoicePaymentRules.PaymentStatus(paidAmount, invoice.TotalAmount));
        })];
    }

    private static async Task<List<ReportRow>> PurchaseRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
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
        return [.. invoices.Select(invoice =>
        {
            var paidAmount = paid.GetValueOrDefault(invoice.Id);
            return (ReportRow)new PurchaseReportRow(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.InvoiceDate,
                suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                invoice.TotalAmount,
                paidAmount,
                invoice.TotalAmount - paidAmount,
                InvoicePaymentRules.PaymentStatus(paidAmount, invoice.TotalAmount));
        })];
    }

    private static async Task<List<ReportRow>> ProductSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var invoiceIds = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => invoiceIds.Contains(item.SalesInvoiceId)).ToListAsync(token);
        var productIds = lines.Where(item => item.ProductId.HasValue).Select(item => item.ProductId!.Value).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, Product>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, token);
        return [.. lines.GroupBy(item => (item.ProductId, CustomName: item.ProductId is null ? item.ProductNameSnapshot : null)).Select(group =>
        {
            var product = group.Key.ProductId is { } productId ? products.GetValueOrDefault(productId) : null;
            var revenue = group.Sum(item => item.LineTotal);
            var cost = group.Sum(item => item.Quantity * (product?.PurchasePrice ?? 0m));
            return (ReportRow)new ProductSalesReportRow(
                product?.ProductCode ?? string.Empty,
                product?.ProductName ?? group.Key.CustomName ?? string.Empty,
                group.Sum(item => item.Quantity),
                revenue,
                product is null ? null : revenue - cost);
        })];
    }

    private static async Task<List<ReportRow>> CategorySales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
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
        return [.. lines.Where(line => line.ProductId.HasValue && products.ContainsKey(line.ProductId.Value))
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].CategoryId).Select(group => (ReportRow)new CategorySalesReportRow(
                categories.GetValueOrDefault(group.Key, string.Empty),
                group.Select(item => item.SalesInvoiceId).Distinct().Count(),
                group.Sum(item => item.Quantity),
                group.Sum(item => item.LineTotal)))];
    }

    private static async Task<List<ReportRow>> BrandSales(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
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
        return [.. lines.Where(line => line.ProductId.HasValue && products.TryGetValue(line.ProductId.Value, out var product) && product.BrandId.HasValue)
            .GroupBy(line => products[line.ProductId.GetValueOrDefault()].BrandId!.Value).Select(group => (ReportRow)new BrandSalesReportRow(
                brands.GetValueOrDefault(group.Key, string.Empty),
                group.Select(item => item.SalesInvoiceId).Distinct().Count(),
                group.Sum(item => item.Quantity),
                group.Sum(item => item.LineTotal)))];
    }

    private static async Task<List<ReportRow>> StockRows(IUnitOfWork uow, bool onlyLow, CancellationToken token)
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
        return [.. products.Select(product =>
        {
            var quantity = balances.GetValueOrDefault(product.Id, product.OpeningStock);
            return (StockReportRow)new StockReportRow(
                product.Id,
                product.Id,
                product.ProductCode,
                product.ProductName,
                categories.GetValueOrDefault(product.CategoryId, string.Empty),
                product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty,
                quantity,
                product.MinimumStock,
                quantity * product.PurchasePrice);
        }).Where(row => !onlyLow || row.CurrentStock > 0 && row.CurrentStock <= row.MinimumStock)
            .Cast<ReportRow>()];
    }

    private static async Task<List<ReportRow>> MovementRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var from = new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(request.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var movements = await uow.Repository<StockMovement>().Query().Where(item => item.OccurredAt >= from && item.OccurredAt < to).ToListAsync(token);
        var productIds = movements.Select(item => item.ProductId).Distinct().ToArray();
        var products = productIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Product>().Query().Where(item => productIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ProductName, token);
        return [.. movements.Select(item => (ReportRow)new StockMovementReportRow(
            item.Id,
            item.OccurredAt,
            products.GetValueOrDefault(item.ProductId, string.Empty),
            item.MovementType,
            item.QuantityIn,
            item.QuantityOut,
            item.BalanceAfter,
            item.ReferenceNumber ?? string.Empty))];
    }

    private static async Task<List<ReportRow>> ProfitAndLoss(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var sales = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var purchases = await uow.Repository<PurchaseInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").ToListAsync(token);
        var salesReturns = await uow.Repository<SalesReturn>().Query().Where(item => item.ReturnDate >= request.From && item.ReturnDate <= request.To).ToListAsync(token);
        var purchaseReturns = await uow.Repository<PurchaseReturn>().Query().Where(item => item.ReturnDate >= request.From && item.ReturnDate <= request.To).ToListAsync(token);
        var months = sales.Select(item => new DateOnly(item.InvoiceDate.Year, item.InvoiceDate.Month, 1))
            .Concat(purchases.Select(item => new DateOnly(item.InvoiceDate.Year, item.InvoiceDate.Month, 1)))
            .Concat(salesReturns.Select(item => new DateOnly(item.ReturnDate.Year, item.ReturnDate.Month, 1)))
            .Concat(purchaseReturns.Select(item => new DateOnly(item.ReturnDate.Year, item.ReturnDate.Month, 1))).Distinct().Order().ToArray();
        return [.. months.Select(month =>
        {
            var s = sales.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount);
            var p = purchases.Where(item => item.InvoiceDate.Year == month.Year && item.InvoiceDate.Month == month.Month).Sum(item => item.TotalAmount);
            var sr = salesReturns.Where(item => item.ReturnDate.Year == month.Year && item.ReturnDate.Month == month.Month).Sum(item => item.TotalAmount);
            var pr = purchaseReturns.Where(item => item.ReturnDate.Year == month.Year && item.ReturnDate.Month == month.Month).Sum(item => item.TotalAmount);
            return (ReportRow)new ProfitAndLossReportRow(
                month.ToString("yyyy-MM"),
                s,
                sr,
                p,
                pr,
                0m,
                s - sr - p + pr,
                s - sr - p + pr);
        })];
    }

    private static async Task<List<ReportRow>> GstRows(IUnitOfWork uow, RunReportQuery request, CancellationToken token)
    {
        var ids = await uow.Repository<SalesInvoice>().Query().Where(item => item.InvoiceDate >= request.From && item.InvoiceDate <= request.To && item.Status == "Posted").Select(item => item.Id).ToArrayAsync(token);
        var lines = await uow.Repository<SalesInvoiceLine>().Query().Where(item => ids.Contains(item.SalesInvoiceId)).ToListAsync(token);
        return [.. lines.GroupBy(item => item.HsnCodeSnapshot ?? string.Empty).Select(group =>
        {
            var taxable = group.Sum(item => item.Quantity * item.SellingPrice - item.DiscountAmount);
            var tax = group.Sum(item => item.TaxAmount);
            return (ReportRow)new GstReportRow(group.Key, taxable, tax / 2m, tax / 2m, 0m, tax);
        })];
    }

    private static async Task<List<ReportRow>> OutstandingRows(IUnitOfWork uow, bool customer, CancellationToken token)
    {
        if (customer)
        {
            var invoices = await InvoiceListHandler.SalesRecords(uow, token);
            var result = invoices.Cast<SalesInvoiceListRecord>()
                .Where(item => item.BalanceAmount > 0)
                .Select(item => (ReportRow)new OutstandingReportRow(
                    item.CustomerName,
                    item.InvoiceNumber,
                    item.InvoiceDate,
                    item.InvoiceDate,
                    item.TotalAmount,
                    item.PaidAmount,
                    item.BalanceAmount))
                .ToList();
            return result;
        }
        var purchases = await InvoiceListHandler.PurchaseRecords(uow, token);
        return [.. purchases.Cast<PurchaseInvoiceListRecord>()
            .Where(item => item.BalanceAmount > 0)
            .Select(item => (ReportRow)new OutstandingReportRow(
                item.SupplierName,
                item.InvoiceNumber,
                item.InvoiceDate,
                item.InvoiceDate,
                item.TotalAmount,
                item.PaidAmount,
                item.BalanceAmount))];
    }
}
