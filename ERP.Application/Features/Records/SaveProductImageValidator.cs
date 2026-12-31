namespace ERP.Application.Features.Records;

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
