namespace ERP.Application.Features.Commerce;

public sealed class CreateSalesReturnHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateSalesReturnCommand, OperationResult<bool>>
{
    /// <summary>Records a sales return against its source invoice.</summary>
    public async Task<OperationResult<bool>> Handle(CreateSalesReturnCommand command, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, command.Request.SalesId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The sales invoice does not exist.");
        return await ReturnProcessor.ProcessSalesAsync(unitOfWork, invoice, command.Request, cancellationToken);
    }
}
