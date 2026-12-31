namespace ERP.Application.Features.Commerce;

public sealed class StorefrontProductsQueryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<StorefrontProductsQuery, OperationResult<PageResult<StorefrontProduct>>>
{
    /// <summary>Returns a page of active products available to the public storefront.</summary>
    public async Task<OperationResult<PageResult<StorefrontProduct>>> Handle(
        StorefrontProductsQuery query, CancellationToken cancellationToken)
    {
        var page = query.Page.Page;
        var pageSize = query.Page.PageSize;
        var productsQuery = unitOfWork.Repository<Product>().Query().Where(product => product.IsActive);
        var search = query.Page.Search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(search))
        {
            productsQuery = productsQuery.Where(product =>
                product.ProductName.ToLower().Contains(search) ||
                product.ProductCode.ToLower().Contains(search) ||
                (product.Barcode != null && product.Barcode.ToLower().Contains(search)));
        }

        var totalCount = await productsQuery.CountAsync(cancellationToken);
        var products = await productsQuery
            .OrderBy(product => product.ProductName)
            .ThenBy(product => product.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var productIds = products.Select(product => product.Id).ToArray();
        var brandIds = products.Where(product => product.BrandId.HasValue)
            .Select(product => product.BrandId!.Value)
            .Distinct()
            .ToArray();
        var brands = await unitOfWork.Repository<Brand>().Query()
            .Where(brand => brandIds.Contains(brand.Id))
            .Select(brand => new { brand.Id, brand.Name, brand.CompanyName })
            .ToDictionaryAsync(brand => brand.Id, cancellationToken);
        var balances = await unitOfWork.Repository<StockBalance>().Query()
            .Where(balance => productIds.Contains(balance.ProductId))
            .ToListAsync(cancellationToken);
        var imageProductIds = await unitOfWork.Repository<ProductImage>().Query()
            .Where(image => productIds.Contains(image.ProductId) && image.IsPrimary)
            .Select(image => image.ProductId)
            .ToArrayAsync(cancellationToken);
        var balancesByProduct = balances.GroupBy(balance => balance.ProductId)
            .ToDictionary(group => group.Key, group => group.Sum(balance => balance.Quantity));
        var items = products.Select(product =>
        {
            var stock = balancesByProduct.TryGetValue(product.Id, out var quantity) ? quantity : product.OpeningStock;
            var brand = product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId) : null;
            return new StorefrontProduct(
                product.Id,
                product.ProductCode,
                product.ProductName,
                brand?.Name,
                brand?.CompanyName,
                product.Description,
                product.SellingPrice,
                product.GstPercentage,
                stock > 0,
                imageProductIds.Contains(product.Id) ? $"/storefront/products/{product.Id}/image" : null);
        }).ToArray();

        return OperationResult<PageResult<StorefrontProduct>>.Success(
            new PageResult<StorefrontProduct>(items, totalCount, page, pageSize));
    }
}
