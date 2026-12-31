namespace ERP.Application.Features.Commerce;

public sealed class CreateGuestOrderValidator : AbstractValidator<CreateGuestOrderCommand>
{
    public CreateGuestOrderValidator()
    {
        RuleFor(command => command.Request.CustomerName).NotEmpty().MaximumLength(200);
        RuleFor(command => command.Request.CustomerPhone)
            .NotEmpty()
            .MaximumLength(32)
            .Matches(@"^[+\d\s()./-]{7,32}$")
            .Must(phone => phone.Count(char.IsDigit) >= 7)
            .WithMessage("Enter a valid phone number with at least seven digits.");
        RuleFor(command => command.Request.Lines)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .NotEmpty()
            .Must(lines => lines.Count <= 20)
            .WithMessage("An order can contain up to 20 different products.")
            .Must(lines => lines.Select(line => line.ProductId).Distinct().Count() == lines.Count)
            .WithMessage("Each product can only appear once in an order.");
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).GreaterThan(0);
            line.RuleFor(item => item.Quantity)
                .GreaterThan(0)
                .LessThanOrEqualTo(10000)
                .Must(quantity => decimal.Round(quantity, 4) == quantity)
                .WithMessage("Quantity can have up to four decimal places.");
        });
    }
}
