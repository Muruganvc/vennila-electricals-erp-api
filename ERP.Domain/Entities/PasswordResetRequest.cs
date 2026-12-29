namespace ERP.Domain.Entities;

public sealed class PasswordResetRequest : Entity
{
    public long UserId { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset? HandledAt { get; set; }
    public long? HandledBy { get; set; }
}
