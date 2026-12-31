namespace ERP.Application.Features.Commerce;

[JsonDerivedType(typeof(SalesReturnRecord))]
[JsonDerivedType(typeof(PurchaseReturnRecord))]
[JsonDerivedType(typeof(CustomerPaymentRecord))]
[JsonDerivedType(typeof(SupplierPaymentRecord))]
public abstract record DocumentRecord : ICommerceSearchRecord
{
    public abstract IEnumerable<string?> SearchValues { get; }

    /// <summary>Returns the value for a requested field, or null when the field is not supported.</summary>
    public string? GetValue(string key) => null;
}
