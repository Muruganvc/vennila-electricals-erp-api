namespace ERP.Domain.Entities;

public sealed class OutboxMessage : Entity
{
    public DateTimeOffset OccurredAt { get; set; }
    public string MessageType { get; set; } = string.Empty;
    public System.Text.Json.JsonDocument PayloadJson { get; set; } = System.Text.Json.JsonDocument.Parse("{}");
    public Guid? CorrelationId { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? Error { get; set; }
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}