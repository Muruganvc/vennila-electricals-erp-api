namespace ERP.Application.Features.Inventory;

public sealed class StockTransferValidator : AbstractValidator<TransferStockCommand>
{
    public StockTransferValidator()
    {
        RuleFor(command => command.Request.ProductId).NotEmpty();
        RuleFor(command => command.Request.FromLocationId).NotEmpty();
        RuleFor(command => command.Request.ToLocationId).NotEmpty().NotEqual(command => command.Request.FromLocationId);
        RuleFor(command => command.Request.Quantity).GreaterThan(0);
        RuleFor(command => command.Request.Note).MaximumLength(1000);
    }
}
