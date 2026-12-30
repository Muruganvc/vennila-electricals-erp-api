namespace ERP.Domain.Entities;

public sealed class AttendanceSettings : AuditedEntity
{
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
    public string WorkingDays { get; set; } = "Monday,Tuesday,Wednesday,Thursday,Friday,Saturday";
}
