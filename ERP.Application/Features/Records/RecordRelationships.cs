using System.Text.Json;
using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Records;

internal static class RecordRelationships
{
    public static async Task<OperationResult<bool>> ApplyAsync<TEntity>(
        IUnitOfWork unitOfWork,
        TEntity entity,
        JsonElement body,
        CancellationToken cancellationToken)
        where TEntity : Entity
    {
        if (entity is AppUser user && TryReadIds(body, "roleIds", out var roleIds))
        {
            var repository = unitOfWork.Repository<UserRole>();
            var existing = await repository.GetListByIdAsync(item => item.UserId == user.Id, cancellationToken);
            var existingRoleIds = existing.Select(item => item.RoleId).ToHashSet();
            var requestedRoleIds = roleIds.ToHashSet();
            foreach (var removed in existing.Where(item => !requestedRoleIds.Contains(item.RoleId)))
                repository.Remove(removed);
            await repository.AddRangeAsync(requestedRoleIds.Except(existingRoleIds)
                .Select(roleId => new UserRole { UserId = user.Id, RoleId = roleId }), cancellationToken);
            if (existingRoleIds.Except(requestedRoleIds).Any() || requestedRoleIds.Except(existingRoleIds).Any())
                await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (entity is Role role && TryReadIds(body, "permissionIds", out var permissionIds))
        {
            var repository = unitOfWork.Repository<RolePermission>();
            var existing = await repository.GetListByIdAsync(item => item.RoleId == role.Id, cancellationToken);
            var existingPermissionIds = existing.Select(item => item.PermissionId).ToHashSet();
            var requestedPermissionIds = permissionIds.ToHashSet();
            foreach (var removed in existing.Where(item => !requestedPermissionIds.Contains(item.PermissionId)))
                repository.Remove(removed);
            await repository.AddRangeAsync(requestedPermissionIds.Except(existingPermissionIds)
                .Select(permissionId => new RolePermission { RoleId = role.Id, PermissionId = permissionId }), cancellationToken);
            if (existingPermissionIds.Except(requestedPermissionIds).Any() || requestedPermissionIds.Except(existingPermissionIds).Any())
                await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (entity is Brand brand)
        {
            var parsedCategoryIds = ReadCategoryIds(body);
            if (!parsedCategoryIds.IsSuccess)
                return OperationResult<bool>.ValidationFailure(parsedCategoryIds.Errors);

            if (parsedCategoryIds.Value is { } categoryIds)
            {
                if (categoryIds.Length > 0 && await unitOfWork.Repository<Category>().Query()
                        .CountAsync(item => categoryIds.Contains(item.Id), cancellationToken) != categoryIds.Length)
                    return OperationResult<bool>.ValidationFailure("One or more selected categories do not exist.");

                var productsUsingUnmappedCategories = categoryIds.Length == 0
                    ? await unitOfWork.Repository<Product>().Query().AnyAsync(item => item.BrandId == brand.Id, cancellationToken)
                    : await unitOfWork.Repository<Product>().Query()
                        .AnyAsync(item => item.BrandId == brand.Id && !categoryIds.Contains(item.CategoryId), cancellationToken);
                if (productsUsingUnmappedCategories)
                    return OperationResult<bool>.ValidationFailure("Categories assigned to existing products cannot be removed from this brand.");

                var repository = unitOfWork.Repository<BrandCategory>();
                var existing = await repository.GetListByIdAsync(item => item.BrandId == brand.Id, cancellationToken);
                var existingCategoryIds = existing.Select(item => item.CategoryId).ToHashSet();
                var requestedCategoryIds = categoryIds.ToHashSet();
                foreach (var removed in existing.Where(item => !requestedCategoryIds.Contains(item.CategoryId)))
                    repository.Remove(removed);
                await repository.AddRangeAsync(requestedCategoryIds.Except(existingCategoryIds).Select(categoryId => new BrandCategory
                {
                    BrandId = brand.Id,
                    CategoryId = categoryId
                }), cancellationToken);
                if (existingCategoryIds.Except(requestedCategoryIds).Any() || requestedCategoryIds.Except(existingCategoryIds).Any())
                    await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }
        return OperationResult<bool>.Success(true);
    }

    private static bool TryReadIds(JsonElement body, string propertyName, out long[] ids)
    {
        ids = [];
        if (body.ValueKind != JsonValueKind.Object)
            return false;

        var property = body.EnumerateObject().FirstOrDefault(item => item.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase));
        if (property.Value.ValueKind != JsonValueKind.Array)
            return false;

        ids = property.Value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var number)
                ? number
                : item.ValueKind == JsonValueKind.String && long.TryParse(item.GetString(), out var parsed)
                    ? parsed
                    : (long?)null)
            .Where(value => value.HasValue)
            .Select(value => value!.Value)
            .Distinct()
            .ToArray();
        return true;
    }

    private static OperationResult<long[]?> ReadCategoryIds(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return OperationResult<long[]?>.Success(null);

        var property = body.EnumerateObject().FirstOrDefault(item => item.Name.Equals("categoryIds", StringComparison.OrdinalIgnoreCase));
        if (property.Value.ValueKind == JsonValueKind.Undefined)
            return OperationResult<long[]?>.Success(null);
        if (property.Value.ValueKind != JsonValueKind.Array)
            return OperationResult<long[]?>.ValidationFailure("Categories must be provided as a list.");

        var parsedIds = new List<long>();
        foreach (var item in property.Value.EnumerateArray())
        {
            long id;
            if (item.ValueKind == JsonValueKind.Number)
            {
                if (!item.TryGetInt64(out id) || id <= 0)
                    return OperationResult<long[]?>.ValidationFailure("One or more selected categories are invalid.");
            }
            else if (item.ValueKind == JsonValueKind.String)
            {
                if (!long.TryParse(item.GetString(), out id) || id <= 0)
                    return OperationResult<long[]?>.ValidationFailure("One or more selected categories are invalid.");
            }
            else
            {
                return OperationResult<long[]?>.ValidationFailure("One or more selected categories are invalid.");
            }
            parsedIds.Add(id);
        }

        return OperationResult<long[]?>.Success(parsedIds.Distinct().ToArray());
    }
}
