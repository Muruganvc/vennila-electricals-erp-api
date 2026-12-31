namespace ERP.Application.Features.Commerce;

public sealed class RecordSupplierPaymentHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RecordSupplierPaymentCommand, OperationResult<bool>>
{
    /// <summary>Records a supplier payment and allocates it to the selected invoice.</summary>
    public async Task<OperationResult<bool>> Handle(RecordSupplierPaymentCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var invoice = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, request.PurchaseId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The purchase invoice does not exist.");
        if (invoice.SupplierId != request.SupplierId)
            return OperationResult<bool>.ValidationFailure("The selected supplier does not match the invoice.");
        var allocated = await unitOfWork.Repository<SupplierPaymentAllocation>().Query()
            .Where(item => item.PurchaseInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returned = await unitOfWork.Repository<PurchaseReturn>().Query()
            .Where(item => item.PurchaseInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        if (request.Amount > invoice.TotalAmount - allocated - returned)
            return OperationResult<bool>.ValidationFailure("Payment exceeds the invoice's outstanding balance.");
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await CreatePurchaseInvoiceHandler.AddSupplierPayment(unitOfWork, request.SupplierId, invoice.Id, request.Amount, request.Method, CreateSalesInvoiceHandler.PaymentDateAtUtcMidnight(request.PaidAt), token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}
