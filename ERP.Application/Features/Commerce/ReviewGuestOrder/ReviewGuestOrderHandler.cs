namespace ERP.Application.Features.Commerce;

public sealed class ReviewGuestOrderHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<ReviewGuestOrderCommand, OperationResult<bool>>
{
    /// <summary>Marks a guest order as reviewed when the requested order exists.</summary>
    public async Task<OperationResult<bool>> Handle(ReviewGuestOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await unitOfWork.Repository<GuestOrder>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken);
        if (order is null)
            return OperationResult<bool>.Success(false);
        if (order.Status == "Pending")
        {
            order.Status = "Reviewed";
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return OperationResult<bool>.Success(true);
    }
}
