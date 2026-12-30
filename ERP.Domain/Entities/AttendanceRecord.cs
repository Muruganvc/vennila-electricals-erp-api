namespace ERP.Domain.Entities;

public sealed class AttendanceRecord : AuditedEntity
{
    public long EmployeeId { get; set; }
    public DateOnly WorkDate { get; set; }
    public string Status { get; set; } = "Present";
    public DateTimeOffset? CheckInAt { get; set; }
    public DateTimeOffset? CheckOutAt { get; set; }
    public string? Note { get; set; }
    public string Source { get; set; } = "Self";
}
