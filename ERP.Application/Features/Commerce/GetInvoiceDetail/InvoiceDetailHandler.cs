namespace ERP.Application.Features.Commerce;

public sealed class InvoiceDetailHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<InvoiceDetailQuery, OperationResult<InvoiceDetailRecord?>>
{
    /// <summary>Loads the requested sales or purchase invoice and its line details.</summary>
    public async Task<OperationResult<InvoiceDetailRecord?>> Handle(
        InvoiceDetailQuery request, CancellationToken cancellationToken)
    {
        if (request.Sales)
        {
            var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, request.Id);
            if (invoice is null) return OperationResult<InvoiceDetailRecord?>.Success(null);
            var lines = await unitOfWork.Repository<SalesInvoiceLine>().Query().Where(item => item.SalesInvoiceId == invoice.Id).OrderBy(item => item.LineNumber).ToListAsync(cancellationToken);
            var productIds = lines.Where(line => line.ProductId.HasValue)
                .Select(line => line.ProductId.GetValueOrDefault()).Distinct().ToArray();
            var products = await unitOfWork.Repository<Product>().Query().Where(item => productIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
            var brands = await CreateSalesInvoiceHandler.LoadBrands(unitOfWork, products.Values.Select(product => product.BrandId), cancellationToken);
            var customer = invoice.CustomerId is { } customerId ? await unitOfWork.Repository<Customer>().FindAsync(cancellationToken, customerId) : null;
            var paid = await unitOfWork.Repository<CustomerPaymentAllocation>().Query().Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            var returned = await unitOfWork.Repository<SalesReturn>().Query().Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
            var totals = (invoice.Subtotal, invoice.DiscountAmount, invoice.TaxAmount, invoice.TotalAmount);
            var record = CreateSalesInvoiceHandler.InvoiceRecord(invoice.Id, invoice.InvoiceNumber, customer?.Name ?? "Walk-in", invoice.InvoiceDate, totals, paid + returned, "Cash", lines, products, brands, customer?.Phone);
            return OperationResult<InvoiceDetailRecord?>.Success(new SalesInvoiceDetailRecord(
                record.Id,
                record.InvoiceNumber,
                record.CustomerName,
                record.SupplierName,
                record.PartyName,
                record.InvoiceDate,
                record.Subtotal,
                record.DiscountTotal,
                record.TaxAmount,
                record.TotalAmount,
                paid,
                invoice.TotalAmount - paid - returned,
                InvoicePaymentRules.PaymentStatus(paid + returned, invoice.TotalAmount),
                record.PaymentMethod,
                record.Lines,
                record.CustomerPhone,
                invoice.Notes));
        }
        var purchase = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, request.Id);
        if (purchase is null) return OperationResult<InvoiceDetailRecord?>.Success(null);
        var purchaseLines = await unitOfWork.Repository<PurchaseInvoiceLine>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).OrderBy(item => item.LineNumber).ToListAsync(cancellationToken);
        var purchaseProductIds = purchaseLines.Select(line => line.ProductId).Distinct().ToArray();
        var purchaseProducts = purchaseProductIds.Length == 0
            ? new Dictionary<long, Product>()
            : await unitOfWork.Repository<Product>().Query()
                .Where(item => purchaseProductIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, cancellationToken);
        var purchaseBrands = await CreateSalesInvoiceHandler.LoadBrands(
            unitOfWork, purchaseProducts.Values.Select(product => product.BrandId), cancellationToken);
        var supplier = await unitOfWork.Repository<Supplier>().FindAsync(cancellationToken, purchase.SupplierId);
        var company = await unitOfWork.Repository<CompanyProfile>().Query()
            .FirstOrDefaultAsync(item => item.IsSingleton, cancellationToken);
        var paidAmount = await unitOfWork.Repository<SupplierPaymentAllocation>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returnedAmount = await unitOfWork.Repository<PurchaseReturn>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        return OperationResult<InvoiceDetailRecord?>.Success(new PurchaseInvoiceDetailRecord(
            purchase.Id,
            purchase.InvoiceNumber,
            purchase.SupplierInvoiceNumber,
            supplier?.Name,
            supplier?.Name,
            supplier?.Code,
            supplier?.Phone,
            supplier?.Email,
            supplier?.Gstin,
            supplier?.Address,
            company?.BusinessName,
            company?.LegalName,
            company?.Phone,
            company?.Email,
            company?.Gstin,
            company?.Address,
            purchase.InvoiceDate,
            purchase.Subtotal,
            purchase.DiscountAmount,
            purchase.TaxAmount,
            purchase.TotalAmount,
            paidAmount,
            purchase.TotalAmount - paidAmount - returnedAmount,
            InvoicePaymentRules.PaymentStatus(paidAmount + returnedAmount, purchase.TotalAmount),
            purchaseLines.Select(line =>
            {
                var product = purchaseProducts.GetValueOrDefault(line.ProductId);
                var brand = product?.BrandId is { } brandId ? purchaseBrands.GetValueOrDefault(brandId) : null;
                return new PurchaseInvoiceLineRecord(
                    line.ProductId,
                    line.ProductNameSnapshot,
                    product?.BrandId,
                    brand?.Name,
                    brand?.CompanyName,
                    line.Quantity,
                    line.PurchaseRate,
                    line.DiscountPercentage,
                    line.GstPercentage);
            }).ToArray()));
    }
}
