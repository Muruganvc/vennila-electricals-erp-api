namespace ERP.Application.Features.Commerce;

public sealed record CustomerPaymentRequest(long CustomerId, long SalesId, decimal Amount, string Method, DateOnly PaidAt);
