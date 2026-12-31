namespace ERP.Application.Features.Records;

public sealed class SaveRecordValidator<TEntity> : AbstractValidator<SaveRecordCommand<TEntity>>
    where TEntity : Entity, new()
{
    private static readonly IReadOnlyDictionary<Type, string[]> RequiredFields = new Dictionary<Type, string[]>
    {
        [typeof(Category)] = ["code", "name"],
        [typeof(Subcategory)] = ["categoryId", "name"],
        [typeof(Brand)] = ["name"],
        [typeof(ERP.Domain.Entities.Unit)] = ["name", "abbreviation"],
        [typeof(Supplier)] = ["name"],
        [typeof(Customer)] = ["code", "name"],
        [typeof(TaxRate)] = ["name", "hsnCode", "percentage", "effectiveFrom"],
        [typeof(Product)] = ["productCode", "productName", "categoryId", "unitId", "gstPercentage", "mrp", "purchasePrice", "sellingPrice"],
        [typeof(StockLocation)] = ["code", "name"],
        [typeof(Role)] = ["code", "name", "permissionIds"],
        [typeof(Permission)] = ["key", "name", "category"],
        [typeof(AppSetting)] = ["key", "value"],
        [typeof(AppUser)] = ["userName", "displayName", "email", "roleIds"],
        [typeof(CompanyProfile)] = ["companyName", "legalName", "phone", "invoicePrefix", "receiptPaperWidth"]
    };

    public SaveRecordValidator()
    {
        RuleFor(command => command.Body)
            .Must(body => body.ValueKind == JsonValueKind.Object)
            .WithMessage("A JSON object is required.");
        RuleFor(command => command.Body)
            .Must(ContainsRequiredFields)
            .WithMessage("One or more required fields are missing.");
        RuleFor(command => command.Body)
            .Must(HasValidValues)
            .WithMessage("One or more values are outside the allowed range or format.");
    }

    private static bool ContainsRequiredFields(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return false;
        if (!RequiredFields.TryGetValue(typeof(TEntity), out var names))
            return body.EnumerateObject().Any();
        return names.All(name => RecordBuilder.HasValue(body, name));
    }

    private static bool HasValidValues(JsonElement body)
    {
        if (typeof(TEntity) == typeof(Product))
        {
            if (!InRange(body, "gstPercentage", 0, 100) || !AtLeastZero(body, "mrp", "purchasePrice", "sellingPrice", "wholesalePrice", "openingStock", "minimumStock", "maximumStock"))
                return false;
            if (TryDecimal(body, "minimumStock", out var minimum) && TryDecimal(body, "maximumStock", out var maximum) && maximum < minimum)
                return false;
        }
        else if (typeof(TEntity) == typeof(TaxRate) && !InRange(body, "percentage", 0, 100))
            return false;
        else if (typeof(TEntity) == typeof(ERP.Domain.Entities.Unit) && TryDecimal(body, "decimalPlaces", out var places) && (places < 0 || places > 4))
            return false;
        else if (typeof(TEntity) == typeof(Role) && TryDecimal(body, "roleLevel", out var level) && (level < 1 || level > 100))
            return false;
        return true;
    }

    private static bool AtLeastZero(JsonElement body, params string[] fields) =>
        fields.All(field => !TryDecimal(body, field, out var value) || value >= 0);

    private static bool InRange(JsonElement body, string field, decimal minimum, decimal maximum) =>
        !TryDecimal(body, field, out var value) || value >= minimum && value <= maximum;

    private static bool TryDecimal(JsonElement body, string field, out decimal value)
    {
        value = 0;
        foreach (var property in body.EnumerateObject())
        {
            if (!property.Name.Equals(field, StringComparison.OrdinalIgnoreCase))
                continue;
            return property.Value.ValueKind == JsonValueKind.Number
                ? property.Value.TryGetDecimal(out value)
                : property.Value.ValueKind == JsonValueKind.String && decimal.TryParse(property.Value.GetString(), CultureInfo.InvariantCulture, out value);
        }
        return false;
    }
}
