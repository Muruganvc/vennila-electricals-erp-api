namespace ERP.Application.Features.Commerce;

public sealed class CreatePurchaseInvoiceHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreatePurchaseInvoiceCommand, OperationResult<PurchaseInvoiceCreatedRecord>>
{
    /// <summary>Records a purchase invoice and returns its generated invoice details.</summary>
    public async Task<OperationResult<PurchaseInvoiceCreatedRecord>> Handle(
        CreatePurchaseInvoiceCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var supplier = await unitOfWork.Repository<Supplier>().FindAsync(cancellationToken, request.SupplierId)
            ;
        if (supplier is null)
            return OperationResult<PurchaseInvoiceCreatedRecord>.ValidationFailure("The selected supplier does not exist.");
        var productResult = await CreateSalesInvoiceHandler.LoadProducts(
            unitOfWork, request.Lines.Select(line => line.ProductId), cancellationToken);
        if (!productResult.IsSuccess)
            return OperationResult<PurchaseInvoiceCreatedRecord>.FromFailure(productResult);
        var products = productResult.Value!;
        var locationResult = await CreateSalesInvoiceHandler.PrimaryLocation(unitOfWork, cancellationToken);
        if (!locationResult.IsSuccess)
            return OperationResult<PurchaseInvoiceCreatedRecord>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var totals = InvoiceCalculations.Calculate(request.Lines.Select(line => (line.Quantity, line.PurchaseRate, line.DiscountPercentage, line.GstPercentage)));
        var paymentResult = InvoicePaymentRules.ValidatePayment(request.PaidAmount, totals.Total);
        if (!paymentResult.IsSuccess)
            return OperationResult<PurchaseInvoiceCreatedRecord>.FromFailure(paymentResult);

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = new PurchaseInvoice
            {
                InvoiceNumber = await CreateSalesInvoiceHandler.NextNumber(unitOfWork, "Purchase", "PUR", token),
                SupplierId = supplier.Id,
                SupplierInvoiceNumber = $"PENDING-{Guid.NewGuid():N}",
                InvoiceDate = request.InvoiceDate,
                Status = "Posted",
                Subtotal = totals.Subtotal,
                DiscountAmount = totals.Discount,
                TaxAmount = totals.Tax,
                TotalAmount = totals.Total,
                Notes = request.Notes
            };
            await unitOfWork.Repository<PurchaseInvoice>().AddAsync(invoice, token);
            await unitOfWork.SaveChangesAsync(token);
            invoice.SupplierInvoiceNumber = $"SUPINV-{invoice.Id.ToString("D2", CultureInfo.InvariantCulture)}";
            if (await unitOfWork.Repository<PurchaseInvoice>().Query().AnyAsync(
                    item => item.Id != invoice.Id && item.SupplierId == supplier.Id &&
                            item.SupplierInvoiceNumber == invoice.SupplierInvoiceNumber, token))
                return OperationResult<PurchaseInvoiceCreatedRecord>.ValidationFailure(
                    "The generated supplier invoice number already exists.");
            await unitOfWork.SaveChangesAsync(token);
            var lines = request.Lines.Select((line, index) =>
            {
                var product = products[line.ProductId];
                var amount = InvoiceCalculations.Calculate([(line.Quantity, line.PurchaseRate, line.DiscountPercentage, line.GstPercentage)]);
                return new PurchaseInvoiceLine
                {
                    PurchaseInvoiceId = invoice.Id,
                    LineNumber = index + 1,
                    ProductId = product.Id,
                    ProductCodeSnapshot = product.ProductCode,
                    ProductNameSnapshot = product.ProductName,
                    HsnCodeSnapshot = product.HsnCode,
                    Quantity = line.Quantity,
                    PurchaseRate = line.PurchaseRate,
                    DiscountPercentage = line.DiscountPercentage,
                    DiscountAmount = amount.Discount,
                    GstPercentage = line.GstPercentage,
                    TaxAmount = amount.Tax,
                    LineTotal = amount.Total
                };
            }).ToArray();
            await unitOfWork.Repository<PurchaseInvoiceLine>().AddRangeAsync(lines, token);
            var stockResult = await CreateSalesInvoiceHandler.ApplyStockChanges(unitOfWork, products,
                request.Lines.Select(line => (line.ProductId, line.Quantity)), location.Id, "Purchase", invoice.Id, invoice.InvoiceNumber, token);
            if (!stockResult.IsSuccess)
                return OperationResult<PurchaseInvoiceCreatedRecord>.FromFailure(stockResult);
            if (request.PaidAmount > 0)
                await AddSupplierPayment(unitOfWork, supplier.Id, invoice.Id, request.PaidAmount, request.PaymentMethod, DateTimeOffset.UtcNow, token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<PurchaseInvoiceCreatedRecord>.Success(new PurchaseInvoiceCreatedRecord(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.SupplierInvoiceNumber,
                supplier.Name,
                invoice.InvoiceDate,
                totals.Subtotal,
                totals.Tax,
                totals.Total,
                request.PaidAmount,
                totals.Total - request.PaidAmount,
                InvoicePaymentRules.PaymentStatus(request.PaidAmount, totals.Total)));
        }, cancellationToken);
    }

    internal static async Task AddSupplierPayment(IUnitOfWork unitOfWork, long supplierId, long invoiceId, decimal amount,
        string method, DateTimeOffset paidAt, CancellationToken token)
    {
        var payment = new SupplierPayment
        {
            PaymentNumber = $"SP-{Guid.NewGuid():N}"[..19],
            SupplierId = supplierId,
            Amount = amount,
            PaymentMethod = method,
            PaidAt = paidAt
        };
        await unitOfWork.Repository<SupplierPayment>().AddAsync(payment, token);
        await unitOfWork.SaveChangesAsync(token);
        await unitOfWork.Repository<SupplierPaymentAllocation>().AddAsync(new SupplierPaymentAllocation
        {
            SupplierPaymentId = payment.Id,
            PurchaseInvoiceId = invoiceId,
            Amount = amount
        }, token);
    }
}
