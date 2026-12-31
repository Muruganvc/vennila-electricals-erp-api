namespace ERP.Application.Features.Commerce;

public sealed class CustomerPaymentValidator : AbstractValidator<RecordCustomerPaymentCommand>
{
    public CustomerPaymentValidator()
    {
        RuleFor(command => command.Request.CustomerId).NotEmpty();
        RuleFor(command => command.Request.SalesId).NotEmpty();
        RuleFor(command => command.Request.Amount).GreaterThan(0);
        RuleFor(command => command.Request.Method).Must(InvoicePaymentRules.IsPaymentMethod);
    }
}
