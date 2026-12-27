namespace ERP.Domain.Entities;

public sealed class CustomerPaymentAllocation
{
    public long CustomerPaymentId { get; set; }
    public long SalesInvoiceId { get; set; }
    public decimal Amount { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}