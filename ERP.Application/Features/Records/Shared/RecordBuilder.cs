namespace ERP.Application.Features.Records;

internal static class RecordBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> ProtectedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "code", "createdAt", "updatedAt", "version", "createdBy", "modifiedBy", "passwordHash", "tokenHash", "lastLoginAt", "isSingleton", "isSystem", "roleIds", "permissionIds", "productImage", "productCode"
    };

    /// <summary>Copies eligible JSON fields into writable entity properties.</summary>
    public static void Apply<TEntity>(TEntity entity, JsonElement body, bool updating) where TEntity : Entity
    {
        foreach (var value in body.EnumerateObject())
        {
            if (ProtectedFields.Contains(value.Name) ||
                entity is Supplier && value.Name.Equals("code", StringComparison.OrdinalIgnoreCase) ||
                entity is Category && value.Name.Equals("code", StringComparison.OrdinalIgnoreCase) ||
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

    /// <summary>Reports whether the JSON object contains a non-null, non-empty value for a field.</summary>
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
