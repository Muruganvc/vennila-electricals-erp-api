using ERP.Application.Features.Inventory;
using ERP.Application.Features.Records;
using FluentValidation;
using MediatR;

namespace ERP.Api.Endpoints;

public static class InventoryEndpoints
{
    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/inventory");
        group.MapGet("/stock", async (HttpRequest request, ISender sender, CancellationToken token) =>
            Results.Ok(await sender.Send(new CurrentStockQuery(ReadPageQuery(request), request.Query["alert"], ParseLong(request.Query["productId"])), token)))
            .RequireAuthorization("permission:inventory.read");
        group.MapGet("/movements", async (HttpRequest request, ISender sender, CancellationToken token) =>
            Results.Ok(await sender.Send(new StockMovementsQuery(ReadPageQuery(request), ParseLong(request.Query["productId"])), token)))
            .RequireAuthorization("permission:inventory.read");
        group.MapPost("/adjustments", async (StockAdjustmentRequest request, ISender sender, CancellationToken token) =>
        {
            try
            {
                await sender.Send(new AdjustStockCommand(request), token);
                return Results.NoContent();
            }
            catch (ValidationException exception) { return ValidationProblem(exception); }
        }).RequireAuthorization("permission:inventory.adjust");
        group.MapPost("/transfers", async (StockTransferRequest request, ISender sender, CancellationToken token) =>
        {
            try
            {
                await sender.Send(new TransferStockCommand(request), token);
                return Results.NoContent();
            }
            catch (ValidationException exception) { return ValidationProblem(exception); }
        }).RequireAuthorization("permission:inventory.transfer");
        return endpoints;
    }

    private static PageQuery ReadPageQuery(HttpRequest request)
    {
        var filters = request.Query
            .Where(item => item.Key.StartsWith("filter[", StringComparison.OrdinalIgnoreCase) && item.Key.EndsWith(']'))
            .ToDictionary(item => item.Key[7..^1], item => item.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        return new PageQuery(ParseInt(request.Query["page"], 1), ParseInt(request.Query["pageSize"], 10),
            request.Query["search"], request.Query["sortBy"], request.Query["sortDirection"], filters);
    }

    private static IResult ValidationProblem(ValidationException exception) => ValidationProblemResults.ToProblem(exception);

    private static int ParseInt(string? value, int fallback) => int.TryParse(value, out var parsed) ? parsed : fallback;
    private static long? ParseLong(string? value) => long.TryParse(value, out var parsed) ? parsed : null;
}
