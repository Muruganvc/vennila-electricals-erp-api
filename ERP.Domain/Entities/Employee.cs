namespace ERP.Domain.Entities;

public sealed class Employee : AuditedEntity
{
    public string EmployeeCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Department { get; set; }
    public string? Designation { get; set; }
    public DateOnly? JoinedOn { get; set; }
    public long? UserId { get; set; }
    public bool IsActive { get; set; } = true;
}
