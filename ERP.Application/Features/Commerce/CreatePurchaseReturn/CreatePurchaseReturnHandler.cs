namespace ERP.Application.Features.Commerce;

public sealed class CreatePurchaseReturnHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreatePurchaseReturnCommand, OperationResult<bool>>
{
    /// <summary>Records a purchase return against its source invoice.</summary>
    public async Task<OperationResult<bool>> Handle(CreatePurchaseReturnCommand command, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, command.Request.PurchaseId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The purchase invoice does not exist.");
        return await ReturnProcessor.ProcessPurchaseAsync(unitOfWork, invoice, command.Request, cancellationToken);
    }
}
