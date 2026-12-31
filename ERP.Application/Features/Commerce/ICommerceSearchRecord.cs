namespace ERP.Application.Features.Commerce;

public interface ICommerceSearchRecord
{
    IEnumerable<string?> SearchValues { get; }

    /// <summary>Returns the formatted value for a searchable field, or null when it is unsupported.</summary>
    string? GetValue(string key);
}
