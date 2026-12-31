namespace ERP.Application.Features.Records;

public sealed class RecordDto
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [JsonExtensionData]
    public Dictionary<string, JsonElement> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Serializes a field value and stores it under the supplied case-insensitive key.</summary>
    public void SetValue<TValue>(string key, TValue value) =>
        Fields[key] = JsonSerializer.SerializeToElement(value, JsonOptions);

    /// <summary>Reads a field value as the requested type, throwing when the field is absent.</summary>
    public TValue? GetValue<TValue>(string key) =>
        Fields.TryGetValue(key, out var value)
            ? value.Deserialize<TValue>(JsonOptions)
            : throw new KeyNotFoundException($"The record does not contain a '{key}' field.");
}
