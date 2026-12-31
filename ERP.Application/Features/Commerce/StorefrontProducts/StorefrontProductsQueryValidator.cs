namespace ERP.Application.Features.Commerce;

public sealed class StorefrontProductsQueryValidator : AbstractValidator<StorefrontProductsQuery>
{
    public StorefrontProductsQueryValidator()
    {
        RuleFor(query => query.Page.Page).InclusiveBetween(1, 100000);
        RuleFor(query => query.Page.PageSize).InclusiveBetween(1, 48);
        RuleFor(query => query.Page.Search).MaximumLength(100);
    }
}
