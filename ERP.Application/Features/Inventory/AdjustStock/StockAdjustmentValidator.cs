namespace ERP.Application.Features.Inventory;

public sealed class StockAdjustmentValidator : AbstractValidator<AdjustStockCommand>
{
    public StockAdjustmentValidator()
    {
        RuleFor(command => command.Request.ProductId).NotEmpty();
        RuleFor(command => command.Request.QuantityDelta).NotEqual(0).WithMessage("A non-zero adjustment is required.");
        RuleFor(command => command.Request.Reason).NotEmpty().MaximumLength(1000);
    }
}
