namespace ERP.Application.Features.Commerce;

[JsonDerivedType(typeof(SalesInvoiceListRecord))]
[JsonDerivedType(typeof(PurchaseInvoiceListRecord))]
public abstract record InvoiceListRecord : ICommerceSearchRecord
{
    public abstract IEnumerable<string?> SearchValues { get; }

    /// <summary>Returns the display value for a requested invoice field, or null when it is unsupported.</summary>
    public abstract string? GetValue(string key);
}
