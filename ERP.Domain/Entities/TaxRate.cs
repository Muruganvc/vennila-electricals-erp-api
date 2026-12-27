namespace ERP.Domain.Entities;

public sealed class TaxRate : AuditedEntity
{
    public string Name { get; set; } = string.Empty;
    public string HsnCode { get; set; } = string.Empty;
    public decimal Percentage { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
}