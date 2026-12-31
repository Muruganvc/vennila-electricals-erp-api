namespace ERP.Application.Features.Commerce;

public sealed record CreateSalesInvoiceRequest(
    long? CustomerId,
    DateOnly InvoiceDate,
    IReadOnlyList<SalesLineInput> Lines,
    decimal PaidAmount,
    string PaymentMethod,
    string? Notes,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? CustomerEmail = null,
    string? CustomerAddress = null);
