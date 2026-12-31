namespace ERP.Application.Features.Commerce;

public sealed class SupplierPaymentValidator : AbstractValidator<RecordSupplierPaymentCommand>
{
    public SupplierPaymentValidator()
    {
        RuleFor(command => command.Request.SupplierId).NotEmpty();
        RuleFor(command => command.Request.PurchaseId).NotEmpty();
        RuleFor(command => command.Request.Amount).GreaterThan(0);
        RuleFor(command => command.Request.Method).Must(InvoicePaymentRules.IsPaymentMethod);
    }
}
