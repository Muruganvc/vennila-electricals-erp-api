namespace ERP.Application.Features.Commerce;

public sealed class CreatePurchaseReturnValidator : AbstractValidator<CreatePurchaseReturnCommand>
{
    public CreatePurchaseReturnValidator()
    {
        RuleFor(command => command.Request.PurchaseId).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.Reason).NotEmpty().MaximumLength(1000);
        });
    }
}
