namespace ERP.Api.Endpoints;

public static class LookupEndpoints
{
    /// <summary>Maps routes that provide related-record and permission lookup options.</summary>
    public static IEndpointRouteBuilder MapLookupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/lookups/{resource}", GetOptions);
        endpoints.MapGet("/lookups/brands/{brandId:long}/categories", GetBrandCategoryOptions);
        endpoints.MapGet("/administration/permissions/options", GetPermissionOptions)
            .RequireAuthorization(policy => policy.RequireRole("Super Admin"));
        endpoints.MapGet("/products/by-barcode", GetProductByBarcode);
        return endpoints;
    }

    private static async Task<IResult> GetOptions(
        string resource,
        ClaimsPrincipal principal,
        IUnitOfWork unitOfWork,
        long? customerId,
        CancellationToken cancellationToken)
    {
        string[] requiredPermissions = resource.ToLowerInvariant() switch
        {
            "categories" =>
            [
                "products.read", "products.create", "products.update",
                "categories.read", "categories.create", "categories.update",
                "subcategories.read", "subcategories.create", "subcategories.update",
                "brands.read", "brands.create", "brands.update"
            ],
            "brands" or "units" => ["products.read", "products.create", "products.update"],
            "products" => ["products.read", "sales.read", "sales.create", "purchases.read", "purchases.create"],
            "suppliers" => ["suppliers.read", "purchases.read", "purchases.create"],
            "customers" => ["customers.read", "sales.read", "sales.create"],
            "sales-invoices" => ["sales.read", "sales.return", "customer-payments.create"],
            "customer-payment-customers" => ["customers.read", "sales.read", "customer-payments.create"],
            "customer-payment-invoices" => ["sales.read", "customer-payments.create"],
            "purchase-invoices" => ["purchases.read", "purchases.return", "supplier-payments.create"],
            "stock-locations" => ["inventory.read", "inventory.transfer"],
            "roles" => ["roles.read", "users.create", "users.update"],
            _ => []
        };
        if (!HasAnyPermission(principal, requiredPermissions))
            return Results.Forbid();

        return resource.ToLowerInvariant() switch
        {
            "categories" => Results.Ok(await Options<Category>(unitOfWork, entity => entity.Name, cancellationToken)),
            "brands" => Results.Ok(await Options<Brand>(unitOfWork, entity => entity.Name, cancellationToken)),
            "units" => Results.Ok(await Options<Unit>(unitOfWork, entity => entity.Name, cancellationToken)),
            "suppliers" => Results.Ok(await Options<Supplier>(unitOfWork, entity => entity.Name, cancellationToken)),
            "customers" => Results.Ok(await Options<Customer>(unitOfWork, entity => entity.Name, cancellationToken)),
            "customer-payment-customers" => Results.Ok(await CustomerPaymentCustomerOptions(unitOfWork, cancellationToken)),
            "products" => Results.Ok(await ProductOptions(unitOfWork, cancellationToken)),
            "sales-invoices" => Results.Ok(await SalesInvoiceOptions(unitOfWork, cancellationToken)),
            "customer-payment-invoices" => await CustomerPaymentInvoiceOptions(unitOfWork, customerId, cancellationToken),
            "purchase-invoices" => Results.Ok(await PurchaseInvoiceOptions(unitOfWork, cancellationToken)),
            "stock-locations" => Results.Ok(await Options<StockLocation>(unitOfWork, entity => entity.Name, cancellationToken)),
            "roles" => Results.Ok(await RoleOptions(principal, unitOfWork, cancellationToken)),
            _ => Results.NotFound()
        };
    }

    private static async Task<IResult> GetBrandCategoryOptions(
        long brandId,
        ClaimsPrincipal principal,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        if (!HasAnyPermission(principal, "products.read", "products.create", "products.update"))
            return Results.Forbid();
        if (brandId <= 0)
            return Results.BadRequest(new { message = "A valid brand is required." });

        var categories = await (from mapping in unitOfWork.Repository<BrandCategory>().Query()
                                join category in unitOfWork.Repository<Category>().Query() on mapping.CategoryId equals category.Id
                                where mapping.BrandId == brandId && category.IsActive
                                orderby category.Name
                                select new LookupItem(category.Id, category.Name))
            .ToListAsync(cancellationToken);
        return Results.Ok(categories);
    }

    private static async Task<IResult> GetPermissionOptions(IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var permissions = await unitOfWork.Repository<Permission>().Query()
            .OrderBy(item => item.Category).ThenBy(item => item.Name)
            .Select(item => new PermissionLookupOption(item.Id, item.Name, item.PermissionKey, item.Category))
            .ToListAsync(cancellationToken);
        return Results.Ok(permissions);
    }

    private static async Task<IReadOnlyList<LookupItem>> RoleOptions(
        ClaimsPrincipal principal,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var isSuperAdmin = principal.IsInRole("Super Admin");
        var roles = await unitOfWork.Repository<Role>().Query()
            .Where(item => item.IsActive && (isSuperAdmin || item.Code != "SUPER_ADMIN"))
            .OrderBy(item => item.Name)
            .Select(item => new LookupItem(item.Id, item.Name))
            .ToListAsync(cancellationToken);
        return roles;
    }

    private static async Task<IResult> GetProductByBarcode(string? code, ClaimsPrincipal principal, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (!HasAnyPermission(principal, "products.read", "sales.create", "purchases.create"))
            return Results.Forbid();
        if (string.IsNullOrWhiteSpace(code))
            return Results.BadRequest(new { message = "A barcode is required." });

        var product = await unitOfWork.Repository<Product>().Query()
            .Where(item => item.IsActive && item.Barcode == code.Trim())
            .Select(item => new ProductBarcodeProjection(
                item.Id,
                item.ProductName,
                item.BrandId,
                item.ProductCode,
                item.Barcode,
                item.PurchasePrice,
                item.SellingPrice,
                item.GstPercentage))
            .FirstOrDefaultAsync(cancellationToken);
        if (product is null)
            return Results.NotFound();

        var brand = product.BrandId is { } brandId
            ? await unitOfWork.Repository<Brand>().Query()
                .Where(item => item.Id == brandId)
                .Select(item => new BrandIdentity(item.Name, item.CompanyName))
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        return Results.Ok(new ProductBarcodeLookup(
            product.Id,
            product.ProductName,
            product.BrandId,
            brand?.Name,
            brand?.CompanyName,
            product.ProductCode,
            product.Barcode,
            product.PurchasePrice,
            product.SellingPrice,
            product.GstPercentage));
    }

    private static async Task<IReadOnlyList<ProductLookupOption>> ProductOptions(IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var products = await unitOfWork.Repository<Product>().Query()
            .Where(item => item.IsActive)
            .OrderBy(item => item.ProductName)
            .Select(item => new
            {
                item.Id,
                item.ProductName,
                item.BrandId,
                item.ProductCode,
                item.Barcode,
                item.PurchasePrice,
                item.SellingPrice,
                item.GstPercentage,
                item.OpeningStock
            })
            .ToListAsync(cancellationToken);
        var brandIds = products.Where(item => item.BrandId.HasValue).Select(item => item.BrandId!.Value).Distinct().ToArray();
        var brands = brandIds.Length == 0
            ? new Dictionary<long, BrandIdentity>()
            : await unitOfWork.Repository<Brand>().Query()
                .Where(item => brandIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => new BrandIdentity(item.Name, item.CompanyName), cancellationToken);
        var productIds = products.Select(item => item.Id).ToArray();
        var stockByProduct = productIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await unitOfWork.Repository<StockBalance>().Query()
                .Where(item => productIds.Contains(item.ProductId))
                .GroupBy(item => item.ProductId)
                .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
                .ToDictionaryAsync(item => item.ProductId, item => item.Quantity, cancellationToken);

        return products.Select(product =>
        {
            var brand = product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId) : null;
            return new ProductLookupOption(
                product.Id,
                product.ProductName,
                product.BrandId,
                brand?.Name,
                brand?.CompanyName,
                product.ProductCode,
                product.Barcode,
                product.PurchasePrice,
                product.SellingPrice,
                product.GstPercentage,
                stockByProduct.GetValueOrDefault(product.Id, product.OpeningStock));
        }).ToArray();
    }

    private static async Task<IReadOnlyList<LookupItem>> SalesInvoiceOptions(IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var invoices = await unitOfWork.Repository<SalesInvoice>().Query()
            .OrderByDescending(item => item.InvoiceDate)
            .ThenBy(item => item.InvoiceNumber)
            .Select(item => new LookupItem(item.Id, item.InvoiceNumber))
            .ToListAsync(cancellationToken);
        return invoices;
    }

    private static async Task<IReadOnlyList<LookupItem>> CustomerPaymentCustomerOptions(IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var customers = await unitOfWork.Repository<Customer>().ListAsync(cancellationToken: cancellationToken);
        return customers
            .Where(item => item.IsActive && !string.IsNullOrWhiteSpace(item.Name))
            .GroupBy(item => item.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(item => item.Id).First())
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(item => new LookupItem(item.Id, item.Name.Trim()))
            .ToArray();
    }

    private static async Task<IResult> CustomerPaymentInvoiceOptions(
        IUnitOfWork unitOfWork,
        long? customerId,
        CancellationToken cancellationToken)
    {
        if (customerId is not > 0)
            return Results.Ok(Array.Empty<CustomerPaymentInvoiceOption>());

        var invoices = await unitOfWork.Repository<SalesInvoice>().Query()
            .Where(item => item.CustomerId == customerId)
            .OrderByDescending(item => item.InvoiceDate)
            .ThenBy(item => item.InvoiceNumber)
            .Select(item => new { item.Id, item.InvoiceNumber, item.TotalAmount })
            .ToListAsync(cancellationToken);
        if (invoices.Count == 0)
            return Results.Ok(Array.Empty<CustomerPaymentInvoiceOption>());

        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var allocatedAmounts = await unitOfWork.Repository<CustomerPaymentAllocation>().Query()
            .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, cancellationToken);
        var returnedAmounts = await unitOfWork.Repository<SalesReturn>().Query()
            .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, cancellationToken);

        var options = invoices.Select(item => new CustomerPaymentInvoiceOption(
            item.Id,
            item.InvoiceNumber,
            item.TotalAmount,
            item.TotalAmount - allocatedAmounts.GetValueOrDefault(item.Id) - returnedAmounts.GetValueOrDefault(item.Id)));
        return Results.Ok(options.ToArray());
    }

    private static async Task<IReadOnlyList<LookupItem>> PurchaseInvoiceOptions(IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var invoices = await unitOfWork.Repository<PurchaseInvoice>().Query()
            .OrderByDescending(item => item.InvoiceDate)
            .ThenBy(item => item.InvoiceNumber)
            .Select(item => new LookupItem(item.Id, item.InvoiceNumber))
            .ToListAsync(cancellationToken);
        return invoices;
    }

    private static async Task<IReadOnlyList<LookupItem>> Options<TEntity>(
        IUnitOfWork unitOfWork,
        System.Linq.Expressions.Expression<Func<TEntity, string>> label,
        CancellationToken cancellationToken)
        where TEntity : Entity
    {
        var records = await unitOfWork.Repository<TEntity>().ListAsync(cancellationToken: cancellationToken);
        var labelSelector = label.Compile();
        var activeProperty = typeof(TEntity).GetProperty("IsActive");
        var rows = records
            .Where(item => activeProperty?.GetValue(item) as bool? != false)
            .OrderBy(labelSelector)
            .Select(item => new LookupItem(item.Id, labelSelector(item)))
            .ToArray();
        return rows;
    }

    private sealed record LookupItem(long Value, string Label);
    private sealed record CustomerPaymentInvoiceOption(long Value, string Label, decimal TotalAmount, decimal BalanceAmount);
    private sealed record BrandIdentity(string Name, string? CompanyName);
    private sealed record PermissionLookupOption(long Value, string Label, string Key, string Category);
    private sealed record ProductBarcodeProjection(
        long Id,
        string ProductName,
        long? BrandId,
        string ProductCode,
        string? Barcode,
        decimal PurchasePrice,
        decimal SellingPrice,
        decimal GstPercentage);
    private sealed record ProductBarcodeLookup(
        long Value,
        string Label,
        long? BrandId,
        string? BrandName,
        string? CompanyName,
        string ProductCode,
        string? Barcode,
        decimal PurchasePrice,
        decimal SellingPrice,
        decimal GstPercentage);
    private sealed record ProductLookupOption(
        long Value,
        string Label,
        long? BrandId,
        string? BrandName,
        string? CompanyName,
        string ProductCode,
        string? Barcode,
        decimal PurchasePrice,
        decimal SellingPrice,
        decimal GstPercentage,
        decimal CurrentStock);

    private static bool HasAnyPermission(ClaimsPrincipal principal, params string[] permissions) =>
        principal.IsInRole("Super Admin") ||
        permissions.Length == 0 ||
        permissions.Any(permission => principal.HasClaim("permission", permission));
}
