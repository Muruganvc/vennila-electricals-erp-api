namespace ERP.Application.Features.Commerce;

public sealed class RecordCustomerPaymentHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RecordCustomerPaymentCommand, OperationResult<bool>>
{
    /// <summary>Records a customer payment and allocates it to the selected invoice.</summary>
    public async Task<OperationResult<bool>> Handle(RecordCustomerPaymentCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, request.SalesId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The sales invoice does not exist.");
        if (invoice.CustomerId != request.CustomerId)
            return OperationResult<bool>.ValidationFailure("The selected customer does not match the invoice.");
        var allocated = await unitOfWork.Repository<CustomerPaymentAllocation>().Query()
            .Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returned = await unitOfWork.Repository<SalesReturn>().Query()
            .Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        if (request.Amount > invoice.TotalAmount - allocated - returned)
            return OperationResult<bool>.ValidationFailure("Payment exceeds the invoice's outstanding balance.");
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await CreateSalesInvoiceHandler.AddCustomerPayment(unitOfWork, request.CustomerId, invoice.Id, request.Amount, request.Method, CreateSalesInvoiceHandler.PaymentDateAtUtcMidnight(request.PaidAt), token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}
