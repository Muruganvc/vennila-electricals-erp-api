namespace ERP.Application.Abstractions.Auditing;

public interface ICurrentUserService
{
    long? UserId { get; }
    Guid? CorrelationId { get; }
    string? IpAddress { get; }
}