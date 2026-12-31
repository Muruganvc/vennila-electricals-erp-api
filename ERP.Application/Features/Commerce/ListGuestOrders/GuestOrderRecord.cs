namespace ERP.Application.Features.Commerce;

public sealed record GuestOrderRecord(
    long Id,
    string OrderNumber,
    string CustomerName,
    string CustomerPhone,
    string Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    IReadOnlyList<GuestOrderLineRecord> Lines);
