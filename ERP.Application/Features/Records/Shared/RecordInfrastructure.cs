using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ERP.Domain.Entities;

namespace ERP.Application.Features.Records;

internal static class RecordQuery
{
    private static readonly MethodInfo OrderByMethod = typeof(Queryable).GetMethods()
        .Single(method => method.Name == nameof(Queryable.OrderBy) && method.GetParameters().Length == 2);
    private static readonly MethodInfo OrderByDescendingMethod = typeof(Queryable).GetMethods()
        .Single(method => method.Name == nameof(Queryable.OrderByDescending) && method.GetParameters().Length == 2);

    public static IQueryable<TEntity> ApplySearch<TEntity>(IQueryable<TEntity> query, string? search)
        where TEntity : Entity
    {
        if (string.IsNullOrWhiteSpace(search)) return query;
        var chunks = Regex.Matches(search.Trim().ToLowerInvariant(), @"[a-z]+|\d+")
            .Select(match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (chunks.Length == 0) return query;

        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var stringProperties = typeof(TEntity).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.PropertyType == typeof(string) && property.CanRead && !RecordMapper.IsSensitive(property))
            .ToArray();
        if (stringProperties.Length == 0) return query;

        Expression? allChunks = null;
        foreach (var chunk in chunks)
        {
            Expression? chunkInAnyProperty = null;
            foreach (var property in stringProperties)
            {
                var member = Expression.Property(parameter, property);
                var lowerMember = Expression.Call(member, nameof(string.ToLower), Type.EmptyTypes);
                var contains = Expression.Call(lowerMember, nameof(string.Contains), Type.EmptyTypes, Expression.Constant(chunk));
                chunkInAnyProperty = chunkInAnyProperty is null ? contains : Expression.OrElse(chunkInAnyProperty, contains);
            }
            allChunks = allChunks is null ? chunkInAnyProperty : Expression.AndAlso(allChunks, chunkInAnyProperty!);
        }
        return allChunks is null ? query : query.Where(Expression.Lambda<Func<TEntity, bool>>(allChunks, parameter));
    }

    public static IQueryable<TEntity> ApplyFilters<TEntity>(IQueryable<TEntity> query, IReadOnlyDictionary<string, string>? filters)
        where TEntity : Entity
    {
        if (filters is null) return query;
        foreach (var (key, value) in filters)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            var property = RecordMapper.ResolveProperty(typeof(TEntity), key);
            if (property is null || RecordMapper.IsSensitive(property) || !IsFilterable(property.PropertyType)) continue;
            var parameter = Expression.Parameter(typeof(TEntity), "entity");
            var member = Expression.Property(parameter, property);
            var targetType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? parsed;
            if (key.Equals("status", StringComparison.OrdinalIgnoreCase))
                parsed = value.Equals("active", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase);
            else if (targetType == typeof(Guid))
            {
                if (!Guid.TryParse(value, out var guid)) continue;
                parsed = guid;
            }
            else
            {
                try { parsed = Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture); }
                catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException) { continue; }
            }
            var constant = Expression.Constant(parsed, targetType);
            Expression left = member;
            if (Nullable.GetUnderlyingType(property.PropertyType) is not null) left = Expression.Property(member, "Value");
            query = query.Where(Expression.Lambda<Func<TEntity, bool>>(Expression.Equal(left, constant), parameter));
        }
        return query;
    }

    public static IQueryable<TEntity> ApplySorting<TEntity>(IQueryable<TEntity> query, string? sortBy, string? direction)
        where TEntity : Entity
    {
        var property = RecordMapper.ResolveProperty(typeof(TEntity), sortBy ?? string.Empty) ?? typeof(TEntity).GetProperty("Id")!;
        if (RecordMapper.IsSensitive(property)) property = typeof(TEntity).GetProperty("Id")!;
        var parameter = Expression.Parameter(typeof(TEntity), "entity");
        var selector = Expression.Lambda(Expression.Property(parameter, property), parameter);
        var method = string.Equals(direction, "desc", StringComparison.OrdinalIgnoreCase) ? OrderByDescendingMethod : OrderByMethod;
        return (IQueryable<TEntity>)method.MakeGenericMethod(typeof(TEntity), property.PropertyType).Invoke(null, [query, selector])!;
    }

    private static bool IsFilterable(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(bool) || type.IsEnum || type.IsPrimitive || type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateOnly) || type == typeof(DateTimeOffset);
    }
}

internal static class RecordBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> ProtectedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "createdAt", "updatedAt", "version", "createdBy", "modifiedBy", "passwordHash", "tokenHash", "lastLoginAt", "isSingleton", "isSystem", "roleIds", "permissionIds", "productImage", "employeeCode"
    };

    public static void Apply<TEntity>(TEntity entity, JsonElement body, bool updating) where TEntity : Entity
    {
        foreach (var value in body.EnumerateObject())
        {
            if (ProtectedFields.Contains(value.Name) ||
                entity is Supplier && value.Name.Equals("code", StringComparison.OrdinalIgnoreCase) ||
                updating && entity is Product && value.Name.Equals("openingStock", StringComparison.OrdinalIgnoreCase))
                continue;
            var property = ResolveWriteProperty(typeof(TEntity), value.Name);
            if (property is null || !property.CanWrite || property.SetMethod?.IsPublic != true) continue;
            try
            {
                if (value.Name.Equals("status", StringComparison.OrdinalIgnoreCase) && property.PropertyType == typeof(bool))
                {
                    property.SetValue(entity, value.Value.ValueKind == JsonValueKind.True || value.Value.ValueKind == JsonValueKind.String && value.Value.GetString()?.Equals("active", StringComparison.OrdinalIgnoreCase) == true);
                    continue;
                }
                if (value.Name.Equals("receiptPaperWidth", StringComparison.OrdinalIgnoreCase) && property.Name == "ReceiptWidthMm")
                {
                    var width = value.Value.GetString()?.Replace("mm", string.Empty, StringComparison.OrdinalIgnoreCase);
                    if (short.TryParse(width, out var millimeters)) property.SetValue(entity, millimeters);
                    continue;
                }
                var converted = value.Value.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize(value.Value.GetRawText(), property.PropertyType, JsonOptions);
                property.SetValue(entity, converted);
            }
            catch (JsonException) { }
            catch (ArgumentException) { }
        }
    }

    public static bool HasValue(JsonElement body, string name)
    {
        foreach (var property in body.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || property.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) continue;
            return property.Value.ValueKind != JsonValueKind.Array || property.Value.EnumerateArray().Any();
        }
        return false;
    }

    private static PropertyInfo? ResolveWriteProperty(Type type, string inputName)
    {
        if (inputName.Equals("status", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("IsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (inputName.Equals("gstNumber", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("Gstin", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (inputName.Equals("key", StringComparison.OrdinalIgnoreCase)) return type.GetProperty(type == typeof(Permission) ? "PermissionKey" : "SettingKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (inputName.Equals("value", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("SettingValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (inputName.Equals("companyName", StringComparison.OrdinalIgnoreCase) && type == typeof(CompanyProfile)) return type.GetProperty("BusinessName");
        if (inputName.Equals("receiptPaperWidth", StringComparison.OrdinalIgnoreCase) && type == typeof(CompanyProfile)) return type.GetProperty("ReceiptWidthMm");
        return type.GetProperty(inputName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
    }
}

internal static class RecordMapper
{
    private static readonly JsonNamingPolicy NamingPolicy = JsonNamingPolicy.CamelCase;
    private static readonly HashSet<string> ExcludedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "MustChangePassword", "TokenHash", "PayloadJson", "SettingValue", "CreatedBy", "ModifiedBy", "IsSingleton"
    };

    public static Dictionary<string, object?> ToRecord<TEntity>(TEntity entity) where TEntity : Entity
    {
        var record = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in typeof(TEntity).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!property.CanRead || ExcludedProperties.Contains(property.Name) || !IsScalar(property.PropertyType)) continue;
            var name = NamingPolicy.ConvertName(property.Name);
            var value = property.GetValue(entity);
            record[name] = value;
        }
        var isActive = typeof(TEntity).GetProperty("IsActive");
        if (isActive is not null) record["status"] = (bool)(isActive.GetValue(entity) ?? false) ? "Active" : "Inactive";
        if (entity is Supplier supplier) { record["gstNumber"] = supplier.Gstin; record["outstanding"] = 0m; }
        else if (entity is Customer customer) { record["gstNumber"] = customer.Gstin; record["outstanding"] = 0m; }
        else if (entity is Product product) record["status"] = product.IsActive ? "Active" : "Inactive";
        else if (entity is Permission permission) record["key"] = permission.PermissionKey;
        else if (entity is AppSetting setting) { record["key"] = setting.SettingKey; record["value"] = setting.IsSecret ? null : setting.SettingValue; }
        else if (entity is CompanyProfile company) { record["companyName"] = company.BusinessName; record["gstNumber"] = company.Gstin; record["receiptPaperWidth"] = $"{company.ReceiptWidthMm}mm"; }
        else if (entity is Subcategory subcategory) { record["categoryName"] = string.Empty; record["categoryId"] = subcategory.CategoryId; }
        return record;
    }

    public static PropertyInfo? ResolveProperty(Type type, string inputName)
    {
        var name = inputName.StartsWith("filter[", StringComparison.OrdinalIgnoreCase) && inputName.EndsWith(']') ? inputName[7..^1] : inputName;
        if (name.Equals("status", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("IsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (name.Equals("gstNumber", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("Gstin", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (name.Equals("key", StringComparison.OrdinalIgnoreCase)) return type.GetProperty(type == typeof(Permission) ? "PermissionKey" : "SettingKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (name.Equals("value", StringComparison.OrdinalIgnoreCase)) return type.GetProperty("SettingValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        var property = type.GetProperties(BindingFlags.Instance | BindingFlags.Public).FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || NamingPolicy.ConvertName(candidate.Name).Equals(name, StringComparison.OrdinalIgnoreCase));
        return property is not null && !IsSensitive(property) ? property : null;
    }

    public static bool IsSensitive(PropertyInfo property) => ExcludedProperties.Contains(property.Name);

    private static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(DateOnly) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid) || type == typeof(short) || type == typeof(long);
    }
}
