namespace ERP.Application.Features.Reporting;

public sealed record DashboardSummary(
    int TotalProducts,
    int TotalCategories,
    decimal TotalStockValue,
    decimal TodaysSales,
    decimal TodaysPurchases,
    decimal MonthlySales,
    decimal MonthlyPurchases,
    int LowStockProducts,
    int OutOfStockProducts,
    MonthlySalesPurchasesChart SalesPurchases,
    IReadOnlyList<DashboardActivity> RecentSales,
    IReadOnlyList<DashboardActivity> RecentPurchases,
    IReadOnlyList<TopSellingProduct> TopSellingProducts);
