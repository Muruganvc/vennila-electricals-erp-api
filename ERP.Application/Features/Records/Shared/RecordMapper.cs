namespace ERP.Application.Features.Records;

internal static class RecordMapper
{
    private static readonly JsonNamingPolicy NamingPolicy = JsonNamingPolicy.CamelCase;
    private static readonly HashSet<string> ExcludedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "MustChangePassword", "TokenHash", "PayloadJson", "SettingValue", "CreatedBy", "ModifiedBy", "IsSingleton"
    };

    /// <summary>Maps an entity's safe scalar values to its API record representation.</summary>
    public static RecordDto ToRecord<TEntity>(TEntity entity) where TEntity : Entity
    {
        var record = new RecordDto();
        foreach (var property in typeof(TEntity).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!property.CanRead || ExcludedProperties.Contains(property.Name) || !IsScalar(property.PropertyType)) continue;
            var name = NamingPolicy.ConvertName(property.Name);
            var value = property.GetValue(entity);
            record.SetValue(name, value);
        }
        var isActive = typeof(TEntity).GetProperty("IsActive");
        if (isActive is not null) record.SetValue("status", (bool)(isActive.GetValue(entity) ?? false) ? "Active" : "Inactive");
        if (entity is Supplier supplier) { record.SetValue("gstNumber", supplier.Gstin); record.SetValue("outstanding", 0m); }
        else if (entity is Customer customer) { record.SetValue("gstNumber", customer.Gstin); record.SetValue("outstanding", 0m); }
        else if (entity is Product product) record.SetValue("status", product.IsActive ? "Active" : "Inactive");
        else if (entity is Permission permission) record.SetValue("key", permission.PermissionKey);
        else if (entity is AppSetting setting) { record.SetValue("key", setting.SettingKey); record.SetValue("value", setting.IsSecret ? null : setting.SettingValue); }
        else if (entity is CompanyProfile company) { record.SetValue("companyName", company.BusinessName); record.SetValue("gstNumber", company.Gstin); record.SetValue("receiptPaperWidth", $"{company.ReceiptWidthMm}mm"); }
        else if (entity is Subcategory subcategory) { record.SetValue("categoryName", string.Empty); record.SetValue("categoryId", subcategory.CategoryId); }
        return record;
    }

    /// <summary>Resolves an API field name to a safe entity property.</summary>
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

    /// <summary>Reports whether a property must be omitted from API record output.</summary>
    public static bool IsSensitive(PropertyInfo property) => ExcludedProperties.Contains(property.Name);

    private static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(DateOnly) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid) || type == typeof(short) || type == typeof(long);
    }
}
