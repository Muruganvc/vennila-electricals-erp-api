using System.Security.Claims;
using ERP.Application.Abstractions.Auditing;

namespace ERP.Api.Services;

public sealed class HttpCurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private HttpContext? CurrentContext => httpContextAccessor.HttpContext;

    public long? UserId
    {
        get
        {
            var principal = CurrentContext?.User;
            var claimValue = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? principal?.FindFirst("sub")?.Value;

            return long.TryParse(claimValue, out var userId) ? userId : null;
        }
    }

    public Guid? CorrelationId
    {
        get
        {
            var value = CurrentContext?.Request.Headers["X-Correlation-ID"].FirstOrDefault();
            return Guid.TryParse(value, out var correlationId) ? correlationId : null;
        }
    }

    public string? IpAddress => CurrentContext?.Connection.RemoteIpAddress?.ToString();
}