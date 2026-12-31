namespace ERP.Application.Features.Commerce;

public sealed class DocumentListHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<DocumentListQuery, OperationResult<PageResult<DocumentRecord>>>
{
    /// <summary>Returns a page of commerce documents matching the requested document kind.</summary>
    public async Task<OperationResult<PageResult<DocumentRecord>>> Handle(
        DocumentListQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Page.Search))
            return OperationResult<PageResult<DocumentRecord>>.Success(request.Kind.ToLowerInvariant() switch
            {
                "sales-returns" => await SalesReturnsPage(unitOfWork, request.Page, cancellationToken),
                "purchase-returns" => await PurchaseReturnsPage(unitOfWork, request.Page, cancellationToken),
                "customer-payments" => await CustomerPaymentsPage(unitOfWork, request.Page, cancellationToken),
                "supplier-payments" => await SupplierPaymentsPage(unitOfWork, request.Page, cancellationToken),
                _ => new PageResult<DocumentRecord>([], 0, Math.Max(1, request.Page.Page), Math.Clamp(request.Page.PageSize, 1, 200))
            });

        List<DocumentRecord> records = request.Kind.ToLowerInvariant() switch
        {
            "sales-returns" => await SalesReturns(unitOfWork, cancellationToken),
            "purchase-returns" => await PurchaseReturns(unitOfWork, cancellationToken),
            "customer-payments" => await CustomerPayments(unitOfWork, cancellationToken),
            "supplier-payments" => await SupplierPayments(unitOfWork, cancellationToken),
            _ => []
        };
        if (!string.IsNullOrWhiteSpace(request.Page.Search))
            records = [.. records.Where(row => row.SearchValues.Any(value => value?.Contains(request.Page.Search, StringComparison.OrdinalIgnoreCase) == true))];
        var total = records.Count;
        var page = Math.Max(1, request.Page.Page);
        var size = Math.Clamp(request.Page.PageSize, 1, 200);
        return OperationResult<PageResult<DocumentRecord>>.Success(
            new PageResult<DocumentRecord>(records.Skip((page - 1) * size).Take(size).ToArray(), total, page, size));
    }

    private static async Task<PageResult<DocumentRecord>> SalesReturnsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<SalesReturn>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var invoiceIds = items.Select(item => item.SalesInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<SalesInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            return [.. items.Select(item => (DocumentRecord)new SalesReturnRecord(
                item.Id, item.ReturnNumber, item.SalesInvoiceId, invoices.GetValueOrDefault(item.SalesInvoiceId),
                item.ReturnDate, item.TotalAmount, item.Reason))];
        }, item => item.ReturnDate);
    }

    private static async Task<PageResult<DocumentRecord>> PurchaseReturnsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<PurchaseReturn>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var invoiceIds = items.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<PurchaseInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            return [.. items.Select(item => (DocumentRecord)new PurchaseReturnRecord(
                item.Id, item.ReturnNumber, item.PurchaseInvoiceId, invoices.GetValueOrDefault(item.PurchaseInvoiceId),
                item.ReturnDate, item.TotalAmount, item.Reason))];
        }, item => item.ReturnDate);
    }

    private static async Task<PageResult<DocumentRecord>> CustomerPaymentsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<CustomerPayment>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var customerIds = items.Select(item => item.CustomerId).Distinct().ToArray();
            var customers = customerIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var paymentIds = items.Select(item => item.Id).ToArray();
            var allocations = paymentIds.Length == 0
                ? []
                : await uow.Repository<CustomerPaymentAllocation>().Query()
                    .Where(item => paymentIds.Contains(item.CustomerPaymentId))
                    .ToListAsync(cancellationToken);
            var invoiceIds = allocations.Select(item => item.SalesInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<SalesInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            var invoicesByPayment = allocations
                .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
                .GroupBy(item => item.CustomerPaymentId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.SalesInvoiceId).Distinct().ToArray());
            var invoiceNumbersByPayment = allocations
                .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
                .GroupBy(item => item.CustomerPaymentId)
                .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.SalesInvoiceId]).Distinct()));
            return [.. items.Select(item => (DocumentRecord)new CustomerPaymentRecord(
                item.Id,
                item.PaymentNumber,
                customers.GetValueOrDefault(item.CustomerId),
                invoicesByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
                invoiceNumbersByPayment.GetValueOrDefault(item.Id),
                item.Amount,
                item.PaymentMethod,
                item.PaymentMethod,
                item.PaidAt,
                item.ReferenceNumber))];
        }, item => item.PaidAt);
    }

    private static async Task<PageResult<DocumentRecord>> SupplierPaymentsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<SupplierPayment>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var supplierIds = items.Select(item => item.SupplierId).Distinct().ToArray();
            var suppliers = supplierIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var paymentIds = items.Select(item => item.Id).ToArray();
            var allocations = paymentIds.Length == 0
                ? []
                : await uow.Repository<SupplierPaymentAllocation>().Query()
                    .Where(item => paymentIds.Contains(item.SupplierPaymentId))
                    .ToListAsync(cancellationToken);
            var invoiceIds = allocations.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<PurchaseInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            var invoicesByPayment = allocations
                .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
                .GroupBy(item => item.SupplierPaymentId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.PurchaseInvoiceId).Distinct().ToArray());
            var invoiceNumbersByPayment = allocations
                .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
                .GroupBy(item => item.SupplierPaymentId)
                .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.PurchaseInvoiceId]).Distinct()));
            return [.. items.Select(item => (DocumentRecord)new SupplierPaymentRecord(
                item.Id,
                item.PaymentNumber,
                suppliers.GetValueOrDefault(item.SupplierId),
                invoicesByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
                invoiceNumbersByPayment.GetValueOrDefault(item.Id),
                item.Amount,
                item.PaymentMethod,
                item.PaymentMethod,
                item.PaidAt,
                item.ReferenceNumber))];
        }, item => item.PaidAt);
    }

    private static async Task<PageResult<DocumentRecord>> PageDocuments<TEntity, TDate>(
        IQueryable<TEntity> query,
        PageQuery page,
        CancellationToken token,
        Func<IReadOnlyList<TEntity>, CancellationToken, Task<DocumentRecord[]>> project,
        Expression<Func<TEntity, TDate>> dateSelector)
        where TEntity : Entity
    {
        var total = await query.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var sort = query.OrderByDescending(dateSelector);
        var items = await project(
            await sort.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(token),
            token);
        return new PageResult<DocumentRecord>(items, total, pageNumber, pageSize);
    }

    private static async Task<List<DocumentRecord>> SalesReturns(IUnitOfWork uow, CancellationToken token)
    {
        var returns = await uow.Repository<SalesReturn>().Query().OrderByDescending(item => item.ReturnDate).ToListAsync(token);
        var sales = await uow.Repository<SalesInvoice>().Query().ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        return [.. returns.Select(item => (DocumentRecord)new SalesReturnRecord(item.Id, item.ReturnNumber, item.SalesInvoiceId, sales.GetValueOrDefault(item.SalesInvoiceId), item.ReturnDate, item.TotalAmount, item.Reason))];
    }

    private static async Task<List<DocumentRecord>> PurchaseReturns(IUnitOfWork uow, CancellationToken token)
    {
        var returns = await uow.Repository<PurchaseReturn>().Query().OrderByDescending(item => item.ReturnDate).ToListAsync(token);
        var purchases = await uow.Repository<PurchaseInvoice>().Query().ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        return [.. returns.Select(item => (DocumentRecord)new PurchaseReturnRecord(item.Id, item.ReturnNumber, item.PurchaseInvoiceId, purchases.GetValueOrDefault(item.PurchaseInvoiceId), item.ReturnDate, item.TotalAmount, item.Reason))];
    }

    private static async Task<List<DocumentRecord>> CustomerPayments(IUnitOfWork uow, CancellationToken token)
    {
        var payments = await uow.Repository<CustomerPayment>().Query().OrderByDescending(item => item.PaidAt).ToListAsync(token);
        var customers = await uow.Repository<Customer>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paymentIds = payments.Select(item => item.Id).ToArray();
        var allocations = paymentIds.Length == 0
            ? []
            : await uow.Repository<CustomerPaymentAllocation>().Query()
                .Where(item => paymentIds.Contains(item.CustomerPaymentId))
                .ToListAsync(token);
        var invoiceIds = allocations.Select(item => item.SalesInvoiceId).Distinct().ToArray();
        var invoices = invoiceIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<SalesInvoice>().Query()
                .Where(item => invoiceIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        var invoiceNumbers = allocations
            .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
            .GroupBy(item => item.CustomerPaymentId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.SalesInvoiceId]).Distinct()));
        var invoiceIdsByPayment = allocations
            .GroupBy(item => item.CustomerPaymentId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.SalesInvoiceId).Distinct().ToArray());

        return [.. payments.Select(item => (DocumentRecord)new CustomerPaymentRecord(
            item.Id,
            item.PaymentNumber,
            customers.GetValueOrDefault(item.CustomerId),
            invoiceIdsByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
            invoiceNumbers.GetValueOrDefault(item.Id),
            item.Amount,
            item.PaymentMethod,
            item.PaymentMethod,
            item.PaidAt,
            item.ReferenceNumber))];
    }

    private static async Task<List<DocumentRecord>> SupplierPayments(IUnitOfWork uow, CancellationToken token)
    {
        var payments = await uow.Repository<SupplierPayment>().Query().OrderByDescending(item => item.PaidAt).ToListAsync(token);
        var suppliers = await uow.Repository<Supplier>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paymentIds = payments.Select(item => item.Id).ToArray();
        var allocations = paymentIds.Length == 0
            ? []
            : await uow.Repository<SupplierPaymentAllocation>().Query()
                .Where(item => paymentIds.Contains(item.SupplierPaymentId))
                .ToListAsync(token);
        var invoiceIds = allocations.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
        var invoices = invoiceIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<PurchaseInvoice>().Query()
                .Where(item => invoiceIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        var invoiceNumbers = allocations
            .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
            .GroupBy(item => item.SupplierPaymentId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.PurchaseInvoiceId]).Distinct()));
        var invoiceIdsByPayment = allocations
            .GroupBy(item => item.SupplierPaymentId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.PurchaseInvoiceId).Distinct().ToArray());

        return [.. payments.Select(item => (DocumentRecord)new SupplierPaymentRecord(
            item.Id,
            item.PaymentNumber,
            suppliers.GetValueOrDefault(item.SupplierId),
            invoiceIdsByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
            invoiceNumbers.GetValueOrDefault(item.Id),
            item.Amount,
            item.PaymentMethod,
            item.PaymentMethod,
            item.PaidAt,
            item.ReferenceNumber))];
    }
}
