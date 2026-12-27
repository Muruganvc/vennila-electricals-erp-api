namespace ERP.Application.Features.Records;

public sealed record PageQuery(
    int Page = 1,
    int PageSize = 10,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    IReadOnlyDictionary<string, string>? Filters = null);

public sealed record PageResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
