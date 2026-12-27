namespace ERP.Domain.Entities;

public sealed class CompanyProfile : AuditedEntity
{
    public bool IsSingleton { get; set; } = true;
    public string LegalName { get; set; } = string.Empty;
    public string? BusinessName { get; set; }
    public string? Gstin { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string InvoicePrefix { get; set; } = "INV";
    public short ReceiptWidthMm { get; set; } = 80;
    public string CurrencyCode { get; set; } = "INR";
}