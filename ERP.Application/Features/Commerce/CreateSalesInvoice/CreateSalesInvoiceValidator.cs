namespace ERP.Application.Features.Commerce;

public sealed class CreateSalesInvoiceValidator : AbstractValidator<CreateSalesInvoiceCommand>
{
    public CreateSalesInvoiceValidator()
    {
        RuleFor(command => command.Request.InvoiceDate).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).GreaterThan(0).When(item => item.ProductId.HasValue);
            line.RuleFor(item => item.ProductName).NotEmpty().MaximumLength(200).When(item => !item.ProductId.HasValue);
            line.RuleFor(item => item.QuantityUnit).MaximumLength(16).When(item => !item.ProductId.HasValue);
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.SellingPrice).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.DiscountPercentage).InclusiveBetween(0, 100);
            line.RuleFor(item => item.GstPercentage).InclusiveBetween(0, 100);
        });
        RuleFor(command => command.Request.PaidAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Request.PaymentMethod).Must(InvoicePaymentRules.IsPaymentMethod);
        RuleFor(command => command.Request.Notes).MaximumLength(2000);
        RuleFor(command => command.Request.CustomerName).MaximumLength(200);
        RuleFor(command => command.Request.CustomerPhone)
            .MaximumLength(32)
            .Matches(@"^[+\d\s()./-]{7,32}$")
            .When(command => !string.IsNullOrWhiteSpace(command.Request.CustomerPhone));
        RuleFor(command => command.Request.CustomerPhone)
            .Must(phone => string.IsNullOrWhiteSpace(phone) || phone.Count(char.IsDigit) >= 7)
            .WithMessage("Customer phone must contain at least seven digits.");
        RuleFor(command => command.Request.CustomerEmail)
            .MaximumLength(320)
            .EmailAddress()
            .When(command => !string.IsNullOrWhiteSpace(command.Request.CustomerEmail));
        RuleFor(command => command.Request.CustomerAddress).MaximumLength(1000);
    }

}
