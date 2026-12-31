namespace ERP.Application.Features.Inventory;

public interface IStockRecord
{
    IEnumerable<string?> SearchValues { get; }

    /// <summary>Returns the formatted value for a stock field, or null when it is unsupported.</summary>
    string? GetValue(string key);
}
