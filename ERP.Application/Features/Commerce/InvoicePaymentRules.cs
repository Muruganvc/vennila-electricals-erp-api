namespace ERP.Application.Features.Commerce;

internal static class InvoicePaymentRules
{
    internal static bool IsPaymentMethod(string method) =>
        new[] { "Cash", "UPI", "Card", "Bank Transfer", "Credit" }
            .Contains(method, StringComparer.OrdinalIgnoreCase);

    internal static OperationResult<bool> ValidatePayment(decimal paid, decimal total)
    {
        if (paid < 0 || paid > total)
            return OperationResult<bool>.ValidationFailure("Paid amount cannot be negative or exceed the invoice total.");
        return OperationResult<bool>.Success(true);
    }

    internal static string PaymentStatus(decimal paid, decimal total) =>
        paid >= total ? "Paid" : paid > 0 ? "Partial" : "Unpaid";
}
