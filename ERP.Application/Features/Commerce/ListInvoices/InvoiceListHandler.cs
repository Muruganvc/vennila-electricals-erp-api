namespace ERP.Application.Features.Commerce;

public sealed class InvoiceListHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<InvoiceListQuery, OperationResult<PageResult<InvoiceListRecord>>>
{
    /// <summary>Returns a page of sales or purchase invoices.</summary>
    public async Task<OperationResult<PageResult<InvoiceListRecord>>> Handle(
        InvoiceListQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Page.Search) && string.IsNullOrWhiteSpace(request.Page.SortBy))
            return OperationResult<PageResult<InvoiceListRecord>>.Success(request.Sales
                ? await SalesPage(unitOfWork, request.Page, cancellationToken)
                : await PurchasePage(unitOfWork, request.Page, cancellationToken));

        List<InvoiceListRecord> records = request.Sales
            ? await SalesRecords(unitOfWork, cancellationToken)
            : await PurchaseRecords(unitOfWork, cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.Page.Search))
            records = [.. records.Where(item => item.SearchValues.Any(value => value?.Contains(request.Page.Search, StringComparison.OrdinalIgnoreCase) == true))];
        var count = records.Count;
        if (!string.IsNullOrWhiteSpace(request.Page.SortBy))
            records = string.Equals(request.Page.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? [.. records.OrderByDescending(item => item.GetValue(request.Page.SortBy), StringComparer.OrdinalIgnoreCase)]
                : [.. records.OrderBy(item => item.GetValue(request.Page.SortBy), StringComparer.OrdinalIgnoreCase)];
        var page = Math.Max(1, request.Page.Page);
        var size = Math.Clamp(request.Page.PageSize, 1, 200);
        return OperationResult<PageResult<InvoiceListRecord>>.Success(
            new PageResult<InvoiceListRecord>(records.Skip((page - 1) * size).Take(size).ToArray(), count, page, size));
    }

    private static async Task<PageResult<InvoiceListRecord>> SalesPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var invoicesQuery = uow.Repository<SalesInvoice>().Query();
        var totalCount = await invoicesQuery.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var invoices = await invoicesQuery
            .OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var customerIds = invoices.Where(item => item.CustomerId.HasValue)
            .Select(item => item.CustomerId!.Value).Distinct().ToArray();
        var customers = customerIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<CustomerPaymentAllocation>().Query()
                .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
                .GroupBy(item => item.SalesInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<SalesReturn>().Query()
                .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
                .GroupBy(item => item.SalesInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var items = invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return (InvoiceListRecord)new SalesInvoiceListRecord(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
                invoice.InvoiceDate,
                invoice.Subtotal,
                invoice.TaxAmount,
                invoice.TotalAmount,
                paid,
                invoice.TotalAmount - paid - returned,
                InvoicePaymentRules.PaymentStatus(paid + returned, invoice.TotalAmount));
        }).ToArray();
        return new PageResult<InvoiceListRecord>(items, totalCount, pageNumber, pageSize);
    }

    private static async Task<PageResult<InvoiceListRecord>> PurchasePage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var invoicesQuery = uow.Repository<PurchaseInvoice>().Query();
        var totalCount = await invoicesQuery.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var invoices = await invoicesQuery
            .OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var supplierIds = invoices.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = supplierIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<SupplierPaymentAllocation>().Query()
                .Where(item => invoiceIds.Contains(item.PurchaseInvoiceId))
                .GroupBy(item => item.PurchaseInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<PurchaseReturn>().Query()
                .Where(item => invoiceIds.Contains(item.PurchaseInvoiceId))
                .GroupBy(item => item.PurchaseInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var items = invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return (InvoiceListRecord)new PurchaseInvoiceListRecord(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.SupplierInvoiceNumber,
                suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                invoice.InvoiceDate,
                invoice.Subtotal,
                invoice.TaxAmount,
                invoice.TotalAmount,
                paid,
                invoice.TotalAmount - paid - returned,
                InvoicePaymentRules.PaymentStatus(paid + returned, invoice.TotalAmount));
        }).ToArray();
        return new PageResult<InvoiceListRecord>(items, totalCount, pageNumber, pageSize);
    }

    internal static async Task<List<InvoiceListRecord>> SalesRecords(IUnitOfWork uow, CancellationToken token)
    {
        var invoices = await uow.Repository<SalesInvoice>().Query().OrderByDescending(item => item.InvoiceDate).ToListAsync(token);
        var customerIds = invoices.Where(item => item.CustomerId.HasValue)
            .Select(item => item.CustomerId!.Value).Distinct().ToArray();
        var customers = customerIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = await uow.Repository<CustomerPaymentAllocation>().Query()
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = await uow.Repository<SalesReturn>().Query()
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        return [.. invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return (InvoiceListRecord)new SalesInvoiceListRecord(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.CustomerId is { } id ? customers.GetValueOrDefault(id, "Walk-in") : "Walk-in",
                invoice.InvoiceDate,
                invoice.Subtotal,
                invoice.TaxAmount,
                invoice.TotalAmount,
                paid,
                invoice.TotalAmount - paid - returned,
                InvoicePaymentRules.PaymentStatus(paid + returned, invoice.TotalAmount));
        })];
    }

    internal static async Task<List<InvoiceListRecord>> PurchaseRecords(IUnitOfWork uow, CancellationToken token)
    {
        var invoices = await uow.Repository<PurchaseInvoice>().Query().OrderByDescending(item => item.InvoiceDate).ToListAsync(token);
        var supplierIds = invoices.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = supplierIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = await uow.Repository<SupplierPaymentAllocation>().Query()
            .GroupBy(item => item.PurchaseInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = await uow.Repository<PurchaseReturn>().Query()
            .GroupBy(item => item.PurchaseInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        return [.. invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return (InvoiceListRecord)new PurchaseInvoiceListRecord(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.SupplierInvoiceNumber,
                suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                invoice.InvoiceDate,
                invoice.Subtotal,
                invoice.TaxAmount,
                invoice.TotalAmount,
                paid,
                invoice.TotalAmount - paid - returned,
                InvoicePaymentRules.PaymentStatus(paid + returned, invoice.TotalAmount));
        })];
    }
}
