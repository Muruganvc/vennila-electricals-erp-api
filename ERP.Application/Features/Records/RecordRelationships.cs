using System.Text.Json;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;

namespace ERP.Application.Features.Records;

internal static class RecordRelationships
{
    public static async Task ApplyAsync<TEntity>(
        IUnitOfWork unitOfWork,
        TEntity entity,
        JsonElement body,
        CancellationToken cancellationToken)
        where TEntity : Entity
    {
        if (entity is AppUser user && TryReadIds(body, "roleIds", out var roleIds))
        {
            var repository = unitOfWork.Repository<UserRole>();
            foreach (var existing in await repository.GetListByIdAsync(item => item.UserId == user.Id, cancellationToken))
                repository.Remove(existing);
            await repository.AddRangeAsync(roleIds.Select(roleId => new UserRole { UserId = user.Id, RoleId = roleId }), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (entity is Role role && TryReadIds(body, "permissionIds", out var permissionIds))
        {
            var repository = unitOfWork.Repository<RolePermission>();
            foreach (var existing in await repository.GetListByIdAsync(item => item.RoleId == role.Id, cancellationToken))
                repository.Remove(existing);
            await repository.AddRangeAsync(permissionIds.Select(permissionId => new RolePermission { RoleId = role.Id, PermissionId = permissionId }), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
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
}
