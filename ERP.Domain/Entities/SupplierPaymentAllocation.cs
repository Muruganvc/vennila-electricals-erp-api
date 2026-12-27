namespace ERP.Domain.Entities;

public sealed class SupplierPaymentAllocation
{
    public long SupplierPaymentId { get; set; }
    public long PurchaseInvoiceId { get; set; }
    public decimal Amount { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}