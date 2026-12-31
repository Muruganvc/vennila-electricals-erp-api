namespace ERP.Application.Features.Reporting;

public sealed record DashboardActivity(
    long Id,
    string Reference,
    string PartyName,
    DateOnly Date,
    decimal Amount,
    string Status);
