namespace ERP.Domain.Entities;

public sealed class DatabaseBackupHistory : Entity
{
    public long? UserId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    public Guid? CorrelationId { get; set; }
}
