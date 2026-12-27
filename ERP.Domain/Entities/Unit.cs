namespace ERP.Domain.Entities;

public sealed class Unit : AuditedEntity
{
    public string Name { get; set; } = string.Empty;
    public string Abbreviation { get; set; } = string.Empty;
    public short DecimalPlaces { get; set; }
    public bool IsActive { get; set; } = true;
}