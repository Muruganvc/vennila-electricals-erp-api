namespace ERP.Application.Abstractions.Persistence;

public interface IProductImageStorage
{
    /// <summary>Stores an image and returns the key needed to retrieve or delete it.</summary>
    Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken = default);

    /// <summary>Opens an image by its storage key, or returns null when it is unavailable.</summary>
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>Deletes an image identified by its storage key.</summary>
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}
