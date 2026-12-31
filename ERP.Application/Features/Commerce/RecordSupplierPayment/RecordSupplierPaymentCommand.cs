namespace ERP.Application.Features.Commerce;

public sealed record RecordSupplierPaymentCommand(SupplierPaymentRequest Request) : IRequest<OperationResult<bool>>;
