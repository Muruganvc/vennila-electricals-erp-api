namespace ERP.Domain.Entities;

public sealed class AuditLog
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? CorrelationId { get; set; }
    public string? IpAddress { get; set; }
    public System.Text.Json.JsonDocument? ChangesJson { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}