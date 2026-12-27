using ERP.Application.Abstractions.Auditing;

namespace ERP.Infrastructure.Auditing;

internal sealed class NullCurrentUserService : ICurrentUserService
{
    public long? UserId => null;
    public Guid? CorrelationId => null;
    public string? IpAddress => null;
}