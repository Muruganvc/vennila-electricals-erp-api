namespace ERP.Application.Features.Commerce;

public sealed record RecordCustomerPaymentCommand(CustomerPaymentRequest Request) : IRequest<OperationResult<bool>>;
