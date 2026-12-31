namespace ERP.Application.Features.Commerce;

public sealed class GuestOrdersQueryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<GuestOrdersQuery, OperationResult<PageResult<GuestOrderRecord>>>
{
    /// <summary>Returns a page of guest orders for the administration list.</summary>
    public async Task<OperationResult<PageResult<GuestOrderRecord>>> Handle(
        GuestOrdersQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Clamp(query.Page.Page, 1, 1000000);
        var pageSize = Math.Clamp(query.Page.PageSize, 1, 100);
        var orders = unitOfWork.Repository<GuestOrder>().Query();
        var totalCount = await orders.CountAsync(cancellationToken);
        var pageOrders = await orders.OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var orderIds = pageOrders.Select(order => order.Id).ToArray();
        var lines = await unitOfWork.Repository<GuestOrderLine>().Query()
            .Where(line => orderIds.Contains(line.GuestOrderId))
            .OrderBy(line => line.LineNumber)
            .ToListAsync(cancellationToken);
        var linesByOrder = lines.GroupBy(line => line.GuestOrderId).ToDictionary(group => group.Key, group => group);
        var items = pageOrders.Select(order => new GuestOrderRecord(
            order.Id,
            order.OrderNumber,
            order.CustomerName,
            order.CustomerPhone,
            order.Status,
            order.CreatedAt,
            order.TotalAmount,
            linesByOrder.TryGetValue(order.Id, out var orderLines)
                ? orderLines.Select(line => new GuestOrderLineRecord(line.ProductId, line.ProductNameSnapshot, line.Quantity, line.SellingPrice, line.LineTotal)).ToArray()
                : []))
            .ToArray();
        return OperationResult<PageResult<GuestOrderRecord>>.Success(
            new PageResult<GuestOrderRecord>(items, totalCount, page, pageSize));
    }
}
