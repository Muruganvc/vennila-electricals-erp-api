namespace ERP.Application.Features.Commerce;

public sealed class PendingGuestOrderCountHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<PendingGuestOrderCountQuery, OperationResult<int>>
{
    /// <summary>Returns the number of guest orders awaiting review.</summary>
    public async Task<OperationResult<int>> Handle(PendingGuestOrderCountQuery query, CancellationToken cancellationToken) =>
        OperationResult<int>.Success(await unitOfWork.Repository<GuestOrder>().Query()
            .CountAsync(order => order.Status == "Pending", cancellationToken));
}
