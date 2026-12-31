namespace ERP.Application.Features.Inventory;

internal static class StockPageBuilder
{
    /// <summary>Applies search, field filters, and requested ordering to stock records.</summary>
    public static List<TRecord> FilterSort<TRecord>(List<TRecord> rows, PageQuery query)
        where TRecord : IStockRecord
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
            rows = [.. rows.Where(row => row.SearchValues.Any(value => value?.Contains(query.Search, StringComparison.OrdinalIgnoreCase) == true))];
        if (query.Filters is not null)
            foreach (var filter in query.Filters)
                rows = [.. rows.Where(row => string.Equals(row.GetValue(filter.Key), filter.Value, StringComparison.OrdinalIgnoreCase))];
        if (!string.IsNullOrWhiteSpace(query.SortBy))
            rows = string.Equals(query.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? [.. rows.OrderByDescending(row => row.GetValue(query.SortBy), StringComparer.OrdinalIgnoreCase)]
                : [.. rows.OrderBy(row => row.GetValue(query.SortBy), StringComparer.OrdinalIgnoreCase)];
        return rows;
    }

    /// <summary>Returns the requested page using the stock listing page-size limits.</summary>
    public static PageResult<TRecord> Paginate<TRecord>(List<TRecord> rows, PageQuery query)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);
        return new PageResult<TRecord>(rows.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), rows.Count, page, pageSize);
    }
}
