namespace ERP.Application.Features.Records;

public sealed class SaveProductImageHandler(IUnitOfWork unitOfWork, IProductImageStorage storage)
    : IRequestHandler<SaveProductImageCommand, OperationResult<string>>
{
    /// <summary>Stores an image for a product and returns its storage key.</summary>
    public async Task<OperationResult<string>> Handle(SaveProductImageCommand command, CancellationToken cancellationToken)
    {
        if (await unitOfWork.Repository<Product>().FindAsync(cancellationToken, command.ProductId) is null)
            return OperationResult<string>.ValidationFailure("The selected product does not exist.");

        var extension = SaveProductImageValidator.ExtensionFor(command.ContentType);
        if (string.IsNullOrEmpty(extension))
            return OperationResult<string>.ValidationFailure("Use a JPEG, PNG, or WebP image.");
        var key = await storage.SaveAsync(command.Content, extension, cancellationToken);
        var repository = unitOfWork.Repository<ProductImage>();
        var existing = await repository.GetListByIdAsync(item => item.ProductId == command.ProductId && item.IsPrimary, cancellationToken);
        foreach (var image in existing)
            repository.Remove(image);
        await repository.AddAsync(new ProductImage
        {
            ProductId = command.ProductId,
            StorageKey = key,
            ContentType = command.ContentType,
            FileName = Path.GetFileName(command.FileName),
            FileSizeBytes = command.Size,
            IsPrimary = true
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var image in existing)
            await storage.DeleteAsync(image.StorageKey, cancellationToken);
        return OperationResult<string>.Success($"/api/products/{command.ProductId}/image");
    }
}
