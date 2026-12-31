namespace ERP.Application.Features.Commerce;

internal static class InvoiceCalculations
{
    internal static (decimal Subtotal, decimal Discount, decimal Tax, decimal Total) Calculate(
        IEnumerable<(decimal Quantity, decimal Rate, decimal DiscountPercentage, decimal GstPercentage)> lines)
    {
        decimal subtotal = 0, discount = 0, tax = 0;
        foreach (var line in lines)
        {
            var gross = line.Quantity * line.Rate;
            var lineDiscount = gross * line.DiscountPercentage / 100m;
            subtotal += gross;
            discount += lineDiscount;
            tax += (gross - lineDiscount) * line.GstPercentage / 100m;
        }
        subtotal = Money(subtotal); discount = Money(discount); tax = Money(tax);
        return (subtotal, discount, tax, Money(subtotal - discount + tax));
    }

    internal static decimal Money(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

}
