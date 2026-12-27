namespace ERP.Domain.Entities;

public sealed class InvoiceNumberSequence : IVersionedEntity
{
    public string DocumentType { get; set; } = string.Empty;
    public string FiscalYear { get; set; } = string.Empty;
    public string Prefix { get; set; } = string.Empty;
    public long NextNumber { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; } = 1;
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}