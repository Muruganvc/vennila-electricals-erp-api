using ERP.Application.Abstractions.Persistence;
using ERP.Application.Features.Commerce;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using ERP.Api.Services;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

namespace ERP.Api.Endpoints;

public static class GuestOrderEndpoints
{
    public const string SubmissionRateLimitPolicy = "guest-order-submissions";

    public static RouteGroupBuilder MapGuestOrderEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/storefront/products", async (HttpRequest request, ISender sender, CancellationToken token) =>
        {
            var pageQuery = new PageQuery(
                ParseInt(request.Query["page"], 1),
                ParseInt(request.Query["pageSize"], 24),
                request.Query["search"]);
            try
            {
                return Results.Ok(await sender.Send(new StorefrontProductsQuery(pageQuery), token));
            }
            catch (ValidationException exception)
            {
                return ValidationProblemResults.ToProblem(exception);
            }
        }).AllowAnonymous();

        api.MapGet("/storefront/products/{id:long}/image", GetPublicProductImage)
            .AllowAnonymous();

        api.MapPost("/storefront/orders", async (
            CreateGuestOrderRequest request,
            ISender sender,
            CancellationToken token) =>
        {
            try
            {
                return Results.Ok(await sender.Send(new CreateGuestOrderCommand(request), token));
            }
            catch (ValidationException exception)
            {
                return ValidationProblemResults.ToProblem(exception);
            }
        }).AllowAnonymous().RequireRateLimiting(SubmissionRateLimitPolicy);

        api.MapGet("/guest-orders", async (HttpRequest request, ISender sender, CancellationToken token) =>
        {
            var page = new PageQuery(ParseInt(request.Query["page"], 1), ParseInt(request.Query["pageSize"], 20));
            return Results.Ok(await sender.Send(new GuestOrdersQuery(page), token));
        }).RequireAuthorization("permission:sales.read");

        api.MapGet("/guest-orders/pending-count", async (ISender sender, CancellationToken token) =>
            Results.Ok(await sender.Send(new PendingGuestOrderCountQuery(), token)))
            .RequireAuthorization("permission:sales.read");

        api.MapPost("/guest-orders/{id:long}/review", async (long id, ISender sender, CancellationToken token) =>
        {
            var found = await sender.Send(new ReviewGuestOrderCommand(id), token);
            return found ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization("permission:sales.create");

        return api;
    }

    public static RateLimiterOptions AddGuestOrderRateLimit(this RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(SubmissionRateLimitPolicy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
        return options;
    }

    private static async Task<IResult> GetPublicProductImage(
        long id,
        IUnitOfWork unitOfWork,
        IProductImageStorage storage,
        CancellationToken cancellationToken)
    {
        var isActive = await unitOfWork.Repository<Product>().Query()
            .AnyAsync(product => product.Id == id && product.IsActive, cancellationToken);
        if (!isActive)
            return Results.NotFound();

        var image = await unitOfWork.Repository<ProductImage>().Query()
            .FirstOrDefaultAsync(item => item.ProductId == id && item.IsPrimary, cancellationToken);
        if (image is null)
            return Results.NotFound();

        var content = await storage.OpenReadAsync(image.StorageKey, cancellationToken);
        return content is null ? Results.NotFound() : Results.File(content, image.ContentType);
    }

    private static int ParseInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) ? parsed : fallback;
}
