namespace ERP.Api.Services;

public sealed class LocalProductImageStorage : IProductImageStorage
{
    private static readonly HashSet<string> AllowedExtensions = [".jpg", ".png", ".webp"];
    private readonly string _root;

    public LocalProductImageStorage(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configuredPath = configuration["ProductImages:Path"];
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "product-images")
            : configuredPath);
        Directory.CreateDirectory(_root);
    }

    /// <summary>Saves an image using a generated storage key and returns that key.</summary>
    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!AllowedExtensions.Contains(extension))
            throw new InvalidOperationException("Unsupported product image extension.");
        var key = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(_root, key);
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(target, cancellationToken);
        return key;
    }

    /// <summary>Opens a stored image for reading, or returns null when the key is invalid or absent.</summary>
    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (!IsSafeKey(storageKey))
            return Task.FromResult<Stream?>(null);
        var path = Path.Combine(_root, storageKey);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
        return Task.FromResult(stream);
    }

    /// <summary>Deletes the image identified by a valid storage key when it exists.</summary>
    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (IsSafeKey(storageKey))
        {
            var path = Path.Combine(_root, storageKey);
            if (File.Exists(path))
                File.Delete(path);
        }
        return Task.CompletedTask;
    }

    private static bool IsSafeKey(string key) =>
        !string.IsNullOrWhiteSpace(key) && Path.GetFileName(key) == key &&
        Guid.TryParseExact(Path.GetFileNameWithoutExtension(key), "N", out _) &&
        AllowedExtensions.Contains(Path.GetExtension(key));
}
