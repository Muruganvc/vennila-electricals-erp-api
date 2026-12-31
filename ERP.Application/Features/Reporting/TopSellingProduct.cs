namespace ERP.Application.Features.Reporting;

public sealed record TopSellingProduct(
    long? Id,
    string ProductName,
    string ProductCode,
    decimal QuantitySold,
    decimal Revenue);
