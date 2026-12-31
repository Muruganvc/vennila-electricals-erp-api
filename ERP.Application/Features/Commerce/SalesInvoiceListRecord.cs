namespace ERP.Application.Features.Commerce;

public sealed record SalesInvoiceListRecord(
    long Id,
    string InvoiceNumber,
    string CustomerName,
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
        Id.ToString(), InvoiceNumber, CustomerName, InvoiceDate.ToString(), Subtotal.ToString(),
        TaxAmount.ToString(), TotalAmount.ToString(), PaidAmount.ToString(), BalanceAmount.ToString(), PaymentStatus
    ];

    /// <summary>Returns the formatted value for a supported sales-invoice field.</summary>
    public override string? GetValue(string key) => key.ToLowerInvariant() switch
    {
        "id" => Id.ToString(),
        "invoicenumber" => InvoiceNumber,
        "customername" => CustomerName,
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
