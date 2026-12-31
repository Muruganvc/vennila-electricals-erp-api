namespace ERP.Application.Features.Records;

internal static class RecordEnricher
{
    /// <summary>Adds related labels and calculated values to records for supported entity types.</summary>
    public static async Task EnrichAsync<TEntity>(
        IUnitOfWork unitOfWork,
        IReadOnlyList<TEntity> entities,
        IReadOnlyList<RecordDto> records,
        CancellationToken cancellationToken)
        where TEntity : Entity
    {
        if (entities.Count == 0)
            return;

        if (typeof(TEntity) == typeof(Product))
        {
            var products = entities.Cast<Product>().ToArray();
            var ids = products.Select(item => item.Id).ToArray();
            var categoryIds = products.Select(item => item.CategoryId).Distinct().ToArray();
            var brandIds = products.Where(item => item.BrandId.HasValue).Select(item => item.BrandId!.Value).Distinct().ToArray();
            var unitIds = products.Select(item => item.UnitId).Distinct().ToArray();
            var categories = await unitOfWork.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var brands = await unitOfWork.Repository<Brand>().Query().Where(item => brandIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var units = await unitOfWork.Repository<ERP.Domain.Entities.Unit>().Query().Where(item => unitIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var balances = await unitOfWork.Repository<StockBalance>().Query().Where(item => ids.Contains(item.ProductId))
                .GroupBy(item => item.ProductId)
                .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
                .ToDictionaryAsync(item => item.ProductId, item => item.Quantity, cancellationToken);
            var images = await unitOfWork.Repository<ProductImage>().Query().Where(item => ids.Contains(item.ProductId) && item.IsPrimary)
                .Select(item => item.ProductId).ToHashSetAsync(cancellationToken);
            for (var index = 0; index < products.Length; index++)
            {
                var product = products[index];
                var record = records[index];
                record.SetValue("categoryName", categories.GetValueOrDefault(product.CategoryId, string.Empty));
                record.SetValue("brandName", product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty);
                record.SetValue("unitName", units.GetValueOrDefault(product.UnitId, string.Empty));
                record.SetValue("currentStock", balances.GetValueOrDefault(product.Id, product.OpeningStock));
                if (images.Contains(product.Id))
                    record.SetValue("imageUrl", $"/api/products/{product.Id}/image");
            }
        }
        else if (typeof(TEntity) == typeof(Subcategory))
        {
            var subcategories = entities.Cast<Subcategory>().ToArray();
            var categoryIds = subcategories.Select(item => item.CategoryId).Distinct().ToArray();
            var names = await unitOfWork.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            for (var index = 0; index < subcategories.Length; index++)
                records[index].SetValue("categoryName", names.GetValueOrDefault(subcategories[index].CategoryId, string.Empty));
        }
        else if (typeof(TEntity) == typeof(Brand))
        {
            var brands = entities.Cast<Brand>().ToArray();
            var brandIds = brands.Select(item => item.Id).ToArray();
            var mappings = await unitOfWork.Repository<BrandCategory>().Query()
                .Where(item => brandIds.Contains(item.BrandId))
                .ToListAsync(cancellationToken);
            var categoryIdsByBrand = mappings.GroupBy(item => item.BrandId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.CategoryId).ToArray());
            for (var index = 0; index < brands.Length; index++)
                records[index].SetValue("categoryIds", categoryIdsByBrand.GetValueOrDefault(brands[index].Id, []));
        }
        else if (typeof(TEntity) == typeof(AppUser))
        {
            var users = entities.Cast<AppUser>().ToArray();
            var ids = users.Select(item => item.Id).ToArray();
            var roles = await (from assignment in unitOfWork.Repository<UserRole>().Query()
                               join role in unitOfWork.Repository<Role>().Query() on assignment.RoleId equals role.Id
                               where ids.Contains(assignment.UserId)
                               select new { assignment.UserId, assignment.RoleId, role.Name })
                .ToListAsync(cancellationToken);
            var rolesByUser = roles.GroupBy(item => item.UserId)
                .ToDictionary(group => group.Key, group => group.ToArray());
            for (var index = 0; index < users.Length; index++)
            {
                var assigned = rolesByUser.GetValueOrDefault(users[index].Id, []);
                records[index].SetValue("roleNames", string.Join(", ", assigned.Select(item => item.Name)));
                records[index].SetValue("roleIds", assigned.Select(item => item.RoleId).ToArray());
            }
        }
        else if (typeof(TEntity) == typeof(Role))
        {
            var roles = entities.Cast<Role>().ToArray();
            var ids = roles.Select(item => item.Id).ToArray();
            var userLinks = await unitOfWork.Repository<UserRole>().Query().Where(item => ids.Contains(item.RoleId)).ToListAsync(cancellationToken);
            var permissionLinks = await unitOfWork.Repository<RolePermission>().Query().Where(item => ids.Contains(item.RoleId)).ToListAsync(cancellationToken);
            var usersByRole = userLinks.GroupBy(item => item.RoleId)
                .ToDictionary(group => group.Key, group => group.Count());
            var permissionsByRole = permissionLinks.GroupBy(item => item.RoleId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.PermissionId).ToArray());
            for (var index = 0; index < roles.Length; index++)
            {
                var permissionIds = permissionsByRole.GetValueOrDefault(roles[index].Id, []);
                records[index].SetValue("userCount", usersByRole.GetValueOrDefault(roles[index].Id));
                records[index].SetValue("permissionCount", permissionIds.Length);
                records[index].SetValue("permissionIds", permissionIds);
            }
        }
        else if (typeof(TEntity) == typeof(Supplier))
        {
            var suppliers = entities.Cast<Supplier>().ToArray();
            var ids = suppliers.Select(item => item.Id).ToArray();
            var invoicedBySupplier = await unitOfWork.Repository<PurchaseInvoice>().Query()
                .Where(item => ids.Contains(item.SupplierId))
                .GroupBy(item => item.SupplierId)
                .Select(group => new { SupplierId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.SupplierId, item => item.Amount, cancellationToken);
            var paidBySupplier = await (from payment in unitOfWork.Repository<SupplierPayment>().Query()
                                        join allocation in unitOfWork.Repository<SupplierPaymentAllocation>().Query() on payment.Id equals allocation.SupplierPaymentId
                                        where ids.Contains(payment.SupplierId)
                                        group allocation by payment.SupplierId into grouped
                                        select new { SupplierId = grouped.Key, Amount = grouped.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.SupplierId, item => item.Amount, cancellationToken);
            var returnedBySupplier = await (from invoice in unitOfWork.Repository<PurchaseInvoice>().Query()
                                            join returned in unitOfWork.Repository<PurchaseReturn>().Query() on invoice.Id equals returned.PurchaseInvoiceId
                                            where ids.Contains(invoice.SupplierId)
                                            group returned by invoice.SupplierId into grouped
                                            select new { SupplierId = grouped.Key, Amount = grouped.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.SupplierId, item => item.Amount, cancellationToken);
            for (var index = 0; index < suppliers.Length; index++)
                records[index].SetValue("outstanding", invoicedBySupplier.GetValueOrDefault(suppliers[index].Id) -
                    paidBySupplier.GetValueOrDefault(suppliers[index].Id) -
                    returnedBySupplier.GetValueOrDefault(suppliers[index].Id));
        }
        else if (typeof(TEntity) == typeof(Customer))
        {
            var customers = entities.Cast<Customer>().ToArray();
            var ids = customers.Select(item => item.Id).ToArray();
            var invoicedByCustomer = await unitOfWork.Repository<SalesInvoice>().Query()
                .Where(item => item.CustomerId.HasValue && ids.Contains(item.CustomerId.Value))
                .GroupBy(item => item.CustomerId!.Value)
                .Select(group => new { CustomerId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.CustomerId, item => item.Amount, cancellationToken);
            var paidByCustomer = await (from payment in unitOfWork.Repository<CustomerPayment>().Query()
                                        join allocation in unitOfWork.Repository<CustomerPaymentAllocation>().Query() on payment.Id equals allocation.CustomerPaymentId
                                        where ids.Contains(payment.CustomerId)
                                        group allocation by payment.CustomerId into grouped
                                        select new { CustomerId = grouped.Key, Amount = grouped.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.CustomerId, item => item.Amount, cancellationToken);
            var returnedByCustomer = await (from invoice in unitOfWork.Repository<SalesInvoice>().Query()
                                            join returned in unitOfWork.Repository<SalesReturn>().Query() on invoice.Id equals returned.SalesInvoiceId
                                            where invoice.CustomerId.HasValue && ids.Contains(invoice.CustomerId.Value)
                                            group returned by invoice.CustomerId!.Value into grouped
                                            select new { CustomerId = grouped.Key, Amount = grouped.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.CustomerId, item => item.Amount, cancellationToken);
            for (var index = 0; index < customers.Length; index++)
                records[index].SetValue("outstanding", invoicedByCustomer.GetValueOrDefault(customers[index].Id) -
                    paidByCustomer.GetValueOrDefault(customers[index].Id) -
                    returnedByCustomer.GetValueOrDefault(customers[index].Id));
        }
    }
}
