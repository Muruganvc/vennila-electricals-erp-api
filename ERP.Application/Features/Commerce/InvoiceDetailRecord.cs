namespace ERP.Application.Features.Commerce;

[JsonDerivedType(typeof(SalesInvoiceDetailRecord))]
[JsonDerivedType(typeof(PurchaseInvoiceDetailRecord))]
public abstract record InvoiceDetailRecord;
