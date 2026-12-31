namespace ERP.Application.Features.Commerce;

public sealed record PurchaseInvoiceListRecord(
    long Id,
    string InvoiceNumber,
    string SupplierInvoiceNumber,
    string SupplierName,
    DateOnly InvoiceDate,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceAmount,
    string PaymentStatus) : InvoiceListRecord
{
    public override IEnumerable<string?> SearchValues =>
    [
        Id.ToString(), InvoiceNumber, SupplierInvoiceNumber, SupplierName, InvoiceDate.ToString(),
        Subtotal.ToString(), TaxAmount.ToString(), TotalAmount.ToString(), PaidAmount.ToString(),
        BalanceAmount.ToString(), PaymentStatus
    ];

    /// <summary>Returns the formatted value for a supported purchase-invoice field.</summary>
    public override string? GetValue(string key) => key.ToLowerInvariant() switch
    {
        "id" => Id.ToString(),
        "invoicenumber" => InvoiceNumber,
        "supplierinvoicenumber" => SupplierInvoiceNumber,
        "suppliername" => SupplierName,
        "invoicedate" => InvoiceDate.ToString(),
        "subtotal" => Subtotal.ToString(),
        "taxamount" => TaxAmount.ToString(),
        "totalamount" => TotalAmount.ToString(),
        "paidamount" => PaidAmount.ToString(),
        "balanceamount" => BalanceAmount.ToString(),
        "paymentstatus" => PaymentStatus,
        _ => null
    };
}
