namespace ERP.Domain.Entities;

public sealed class CustomerPayment : CreatedEntity
{
    public string PaymentNumber { get; set; } = string.Empty;
    public long CustomerId { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public DateTimeOffset PaidAt { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
}