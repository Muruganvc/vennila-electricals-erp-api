namespace ERP.Application.Features.Commerce;

public sealed class CreateSalesReturnValidator : AbstractValidator<CreateSalesReturnCommand>
{
    public CreateSalesReturnValidator()
    {
        RuleFor(command => command.Request.SalesId).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.Reason).NotEmpty().MaximumLength(1000);
        });
    }
}
