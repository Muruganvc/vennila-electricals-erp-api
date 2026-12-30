using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace ERP.Api.Endpoints;

public static class RecordEndpoints
{
    private static readonly JsonSerializerOptions WebJsonSerializerOptions = new(JsonSerializerDefaults.Web);

    public static RouteGroupBuilder MapRecordResource<TEntity>(this IEndpointRouteBuilder routes, string pattern, string permission)
        where TEntity : Entity, new()
    {
        var group = routes.MapGroup(pattern);
        group.MapGet("", List<TEntity>).WithName($"List{typeof(TEntity).Name}").RequireAuthorization($"permission:{permission}.read");
        group.MapGet("/{id:long}", Get<TEntity>).WithName($"Get{typeof(TEntity).Name}").RequireAuthorization($"permission:{permission}.read");
        group.MapPost("", Create<TEntity>).WithName($"Create{typeof(TEntity).Name}").RequireAuthorization($"permission:{permission}.create");
        group.MapPut("/{id:long}", Update<TEntity>).WithName($"Update{typeof(TEntity).Name}").RequireAuthorization($"permission:{permission}.update");
        group.MapDelete("/{id:long}", Delete<TEntity>).WithName($"Delete{typeof(TEntity).Name}").RequireAuthorization($"permission:{permission}.delete");
        return group;
    }

    private static async Task<IResult> List<TEntity>(HttpRequest request, ISender sender, CancellationToken cancellationToken)
        where TEntity : Entity
    {
        var filters = request.Query
            .Where(item => item.Key.StartsWith("filter[", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(item => item.Key[7..^1], item => item.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var query = new PageQuery(
            ParseInt(request.Query["page"], 1),
            ParseInt(request.Query["pageSize"], 10),
            request.Query["search"],
            request.Query["sortBy"],
            request.Query["sortDirection"],
            filters);
        var result = await sender.Send(new ListRecordsQuery<TEntity>(query), cancellationToken);
        return OperationResultHttpResults.ToHttpResult(result);
    }

    private static async Task<IResult> Get<TEntity>(long id, ISender sender, CancellationToken cancellationToken)
        where TEntity : Entity
    {
        var record = await sender.Send(new GetRecordQuery<TEntity>(id), cancellationToken);
        return OperationResultHttpResults.ToHttpResult(
            record, value => value is null ? Results.NotFound() : Results.Ok(value));
    }

    private static async Task<IResult> Create<TEntity>(HttpRequest request, ISender sender, HttpContext context,
        ClaimsPrincipal principal, IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
        where TEntity : Entity, new()
    {
        var bodyResult = await ReadBody(request, cancellationToken);
        if (!bodyResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(bodyResult);
        var (body, image) = bodyResult.Value;
        if (await RequestsSuperAdminRole<TEntity>(body, principal, unitOfWork, cancellationToken))
            return Results.Forbid();
        var imageResult = await ReadImage(image, cancellationToken);
        if (!imageResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(imageResult);
        var imageData = imageResult.Value;
        var saveResult = await sender.Send(new SaveRecordCommand<TEntity>(null, body), cancellationToken);
        if (!saveResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(saveResult);
        var record = saveResult.Value;
        if (imageData is not null && record is not null && typeof(TEntity) == typeof(Product))
        {
            var productId = Convert.ToInt64(record["id"], System.Globalization.CultureInfo.InvariantCulture);
            await using var imageContent = new MemoryStream(imageData.Value.Bytes);
            var imageSaveResult = await sender.Send(new SaveProductImageCommand(
                productId, image!.FileName, imageData.Value.ContentType,
                imageData.Value.Bytes.LongLength, imageContent), cancellationToken);
            if (!imageSaveResult.IsSuccess)
                return OperationResultHttpResults.ToHttpResult(imageSaveResult);
            record["imageUrl"] = $"/api/products/{productId}/image";
        }
        return record is null
            ? Results.Problem("The record could not be created.", statusCode: StatusCodes.Status400BadRequest)
            : Results.Created($"{context.Request.Path}/{record["id"]}", record);
    }

    private static async Task<IResult> Update<TEntity>(long id, HttpRequest request, ISender sender,
        ClaimsPrincipal principal, IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
        where TEntity : Entity, new()
    {
        var bodyResult = await ReadBody(request, cancellationToken);
        if (!bodyResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(bodyResult);
        var (body, image) = bodyResult.Value;
        if (await RequestsSuperAdminRole<TEntity>(body, principal, unitOfWork, cancellationToken))
            return Results.Forbid();
        var imageResult = await ReadImage(image, cancellationToken);
        if (!imageResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(imageResult);
        var imageData = imageResult.Value;
        var saveResult = await sender.Send(new SaveRecordCommand<TEntity>(id, body), cancellationToken);
        if (!saveResult.IsSuccess)
            return OperationResultHttpResults.ToHttpResult(saveResult);
        var record = saveResult.Value;
        if (imageData is not null && record is not null && typeof(TEntity) == typeof(Product))
        {
            await using var imageContent = new MemoryStream(imageData.Value.Bytes);
            var imageSaveResult = await sender.Send(new SaveProductImageCommand(
                id, image!.FileName, imageData.Value.ContentType,
                imageData.Value.Bytes.LongLength, imageContent), cancellationToken);
            if (!imageSaveResult.IsSuccess)
                return OperationResultHttpResults.ToHttpResult(imageSaveResult);
            record["imageUrl"] = $"/api/products/{id}/image";
        }
        return record is null ? Results.NotFound() : Results.Ok(record);
    }

    private static async Task<bool> RequestsSuperAdminRole<TEntity>(
        JsonElement body,
        ClaimsPrincipal principal,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
        where TEntity : Entity
    {
        if (typeof(TEntity) != typeof(AppUser) || principal.IsInRole("Super Admin") || body.ValueKind != JsonValueKind.Object)
            return false;

        var roleIdsProperty = body.EnumerateObject()
            .FirstOrDefault(item => item.Name.Equals("roleIds", StringComparison.OrdinalIgnoreCase));
        if (roleIdsProperty.Value.ValueKind != JsonValueKind.Array)
            return false;

        var roleIds = roleIdsProperty.Value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out _) ||
                item.ValueKind == JsonValueKind.String && long.TryParse(item.GetString(), out _))
            .Select(item => item.ValueKind == JsonValueKind.Number ? item.GetInt64() :
                long.Parse(item.GetString()!, System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
        return roleIds.Length > 0 && await unitOfWork.Repository<Role>().Query()
            .AnyAsync(item => item.Code == "SUPER_ADMIN" && roleIds.Contains(item.Id), cancellationToken);
    }

    private static async Task<IResult> Delete<TEntity>(long id, ISender sender, CancellationToken cancellationToken)
        where TEntity : Entity
    {
        var result = await sender.Send(new DeleteRecordCommand<TEntity>(id), cancellationToken);
        return OperationResultHttpResults.ToHttpResult(
            result, deleted => deleted ? Results.NoContent() : Results.NotFound());
    }

    private static int ParseInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) ? parsed : fallback;

    private static async Task<OperationResult<(JsonElement Body, IFormFile? Image)>> ReadBody(
        HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            var body = await request.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
            return OperationResult<(JsonElement Body, IFormFile? Image)>.Success((body, null));
        }

        if (request.ContentLength is > 6 * 1024 * 1024)
            return OperationResult<(JsonElement Body, IFormFile? Image)>.ValidationFailure(
                "The multipart request must be 6 MB or less.");
        var form = await request.ReadFormAsync(cancellationToken);
        var values = form.Where(pair => !pair.Key.Equals("productImage", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToString());
        return OperationResult<(JsonElement Body, IFormFile? Image)>.Success(
            (JsonSerializer.SerializeToElement(values, WebJsonSerializerOptions), form.Files.GetFile("productImage")));
    }

    private static async Task<OperationResult<(byte[] Bytes, string ContentType)?>> ReadImage(
        IFormFile? image, CancellationToken cancellationToken)
    {
        if (image is null || image.Length == 0)
            return OperationResult<(byte[] Bytes, string ContentType)?>.Success(null);
        if (image.Length > 5 * 1024 * 1024)
            return OperationResult<(byte[] Bytes, string ContentType)?>.ValidationFailure(
                "Image size must be 5 MB or less.");
        await using var memory = new MemoryStream((int)image.Length);
        await image.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();
        var contentType = bytes.Length >= 12 && bytes.AsSpan(0, 3).SequenceEqual(new byte[] { 0xFF, 0xD8, 0xFF })
            ? "image/jpeg"
            : bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                ? "image/png"
                : bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP"
                    ? "image/webp"
                    : string.Empty;
        if (string.IsNullOrEmpty(contentType))
            return OperationResult<(byte[] Bytes, string ContentType)?>.ValidationFailure(
                "The uploaded file is not a supported JPEG, PNG, or WebP image.");
        return OperationResult<(byte[] Bytes, string ContentType)?>.Success((bytes, contentType));
    }
}
