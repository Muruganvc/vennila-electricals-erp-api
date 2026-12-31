namespace ERP.Api.Endpoints;

/// <summary>One paginated audit-log result.</summary>
public sealed record AuditLogPageResponse(
    IReadOnlyList<AuditLogResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
