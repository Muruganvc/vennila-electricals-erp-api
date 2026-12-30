using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record SaveProductImageCommand(long ProductId, string FileName, string ContentType, long Size, Stream Content)
    : IRequest<OperationResult<string>>;

public sealed class SaveProductImageValidator : AbstractValidator<SaveProductImageCommand>
{
    private static readonly IReadOnlyDictionary<string, string> SupportedTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    public SaveProductImageValidator()
    {
        RuleFor(command => command.ProductId).NotEmpty();
        RuleFor(command => command.ContentType).Must(SupportedTypes.ContainsKey).WithMessage("Use a JPEG, PNG, or WebP image.");
        RuleFor(command => command.Size).InclusiveBetween(1, 5 * 1024 * 1024).WithMessage("Image size must be 5 MB or less.");
        RuleFor(command => command.FileName).NotEmpty().MaximumLength(260);
    }

    internal static string ExtensionFor(string contentType) => SupportedTypes.GetValueOrDefault(contentType, string.Empty);
}

public sealed class SaveProductImageHandler(IUnitOfWork unitOfWork, IProductImageStorage storage)
    : IRequestHandler<SaveProductImageCommand, OperationResult<string>>
{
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
