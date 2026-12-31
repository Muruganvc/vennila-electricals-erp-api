namespace ERP.Api.Endpoints;

/// <summary>An audited entity operation and its recorded field changes.</summary>
public sealed record AuditLogResponse(
    long Id,
    string? UserName,
    string Action,
    string EntityType,
    string? EntityId,
    DateTimeOffset OccurredAt,
    Guid? CorrelationId,
    string? IpAddress,
    JsonElement? Changes);
