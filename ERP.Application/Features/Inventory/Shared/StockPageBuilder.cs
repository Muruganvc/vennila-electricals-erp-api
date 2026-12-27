using ERP.Application.Features.Records;

namespace ERP.Application.Features.Inventory;

internal static class StockPageBuilder
{
    public static List<Dictionary<string, object?>> FilterSort(List<Dictionary<string, object?>> rows, PageQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
            rows = rows.Where(row => row.Values.Any(value => value?.ToString()?.Contains(query.Search, StringComparison.OrdinalIgnoreCase) == true)).ToList();
        if (query.Filters is not null)
            foreach (var filter in query.Filters)
                rows = rows.Where(row => row.TryGetValue(filter.Key, out var value) && string.Equals(value?.ToString(), filter.Value, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(query.SortBy))
            rows = string.Equals(query.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? rows.OrderByDescending(row => row.GetValueOrDefault(query.SortBy)?.ToString(), StringComparer.OrdinalIgnoreCase).ToList()
                : rows.OrderBy(row => row.GetValueOrDefault(query.SortBy)?.ToString(), StringComparer.OrdinalIgnoreCase).ToList();
        return rows;
    }

    public static PageResult<Dictionary<string, object?>> Paginate(List<Dictionary<string, object?>> rows, PageQuery query)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);
        return new PageResult<Dictionary<string, object?>>(rows.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), rows.Count, page, pageSize);
    }
}
