namespace ERP.Application.Features.Reporting;

public sealed class RunReportValidator : AbstractValidator<RunReportQuery>
{
    private static readonly HashSet<string> SupportedReports = new(StringComparer.OrdinalIgnoreCase)
    {
        "daily-sales", "weekly-sales", "monthly-sales", "yearly-sales", "daily-purchases", "monthly-purchases",
        "sales", "purchases", "product-sales", "category-sales", "brand-sales", "stock", "low-stock",
        "stock-movement", "profit-and-loss", "gst", "supplier-outstanding", "customer-outstanding"
    };

    public RunReportValidator()
    {
        RuleFor(query => query.Key).Must(SupportedReports.Contains).WithMessage("The requested report is not supported.");
        RuleFor(query => query.To).Must((query, to) => to >= query.From).WithMessage("The end date must be on or after the start date.");
    }
}
