using System.Text.Json;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ERP.Api.Endpoints;

/// <summary>One paginated audit-log result.</summary>
public sealed record AuditLogPageResponse(
    IReadOnlyList<AuditLogResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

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

public static class AuditLogEndpoints
{
    public static IEndpointRouteBuilder MapAuditLogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/administration/audit-logs", ListAuditLogs)
            .WithName("ListAuditLogs")
            .WithSummary("List audit log entries")
            .WithDescription("Returns recent audited operations and before/after field changes. Restricted to Super Admin.")
            .Produces<AuditLogPageResponse>(StatusCodes.Status200OK)
            .RequireAuthorization(policy => policy.RequireRole("Super Admin"));

        return endpoints;
    }

    private static async Task<Ok<AuditLogPageResponse>> ListAuditLogs(
        HttpRequest request,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var requestedPage = ParsePositiveInt(request.Query["page"], 1);
        var pageSize = Math.Clamp(ParsePositiveInt(request.Query["pageSize"], 25), 1, 100);
        var search = request.Query["search"].ToString().Trim().ToLowerInvariant();
        var query = unitOfWork.Repository<AuditLog>().Query();

        if (search.Length > 0)
        {
            var userIds = await unitOfWork.Repository<AppUser>().Query()
                .Where(user => user.UserName.ToLower().Contains(search) ||
                    user.DisplayName.ToLower().Contains(search))
                .Select(user => user.Id)
                .ToArrayAsync(cancellationToken);

            query = query.Where(log =>
                log.Action.ToLower().Contains(search) ||
                log.EntityType.ToLower().Contains(search) ||
                log.EntityId != null && log.EntityId.ToLower().Contains(search) ||
                log.UserId != null && userIds.Contains(log.UserId.Value));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        var page = Math.Min(requestedPage, pageCount);
        var entries = await query
            .OrderByDescending(log => log.OccurredAt)
            .ThenByDescending(log => log.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var userIdsOnPage = entries.Where(log => log.UserId.HasValue)
            .Select(log => log.UserId!.Value)
            .Distinct()
            .ToArray();
        var users = userIdsOnPage.Length == 0
            ? new Dictionary<long, string>()
            : await unitOfWork.Repository<AppUser>().Query()
                .Where(user => userIdsOnPage.Contains(user.Id))
                .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);

        var items = entries.Select(log => new AuditLogResponse(
            log.Id,
            log.UserId is { } userId ? users.GetValueOrDefault(userId) : null,
            log.Action,
            log.EntityType,
            log.EntityId,
            log.OccurredAt,
            log.CorrelationId,
            log.IpAddress,
            log.ChangesJson is { } changes ? changes.RootElement.Clone() : null))
            .ToArray();

        return TypedResults.Ok(new AuditLogPageResponse(items, totalCount, page, pageSize));
    }

    private static int ParsePositiveInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
}
