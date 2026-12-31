namespace ERP.Application.Features.Commerce;

public sealed class CreatePurchaseInvoiceValidator : AbstractValidator<CreatePurchaseInvoiceCommand>
{
    public CreatePurchaseInvoiceValidator()
    {
        RuleFor(command => command.Request.SupplierId).NotEmpty();
        RuleFor(command => command.Request.InvoiceDate).NotEmpty();
        RuleFor(command => command.Request.SupplierInvoiceNumber).MaximumLength(80);
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.PurchaseRate).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.DiscountPercentage).InclusiveBetween(0, 100);
            line.RuleFor(item => item.GstPercentage).InclusiveBetween(0, 100);
        });
        RuleFor(command => command.Request.PaidAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Request.PaymentMethod).Must(InvoicePaymentRules.IsPaymentMethod);
        RuleFor(command => command.Request.Notes).MaximumLength(2000);
    }
}
