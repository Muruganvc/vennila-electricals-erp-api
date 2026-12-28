using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Records;

internal static class RecordEnricher
{
    public static async Task EnrichAsync<TEntity>(
        IUnitOfWork unitOfWork,
        IReadOnlyList<TEntity> entities,
        IReadOnlyList<Dictionary<string, object?>> records,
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
            var balances = await unitOfWork.Repository<StockBalance>().Query().Where(item => ids.Contains(item.ProductId)).ToListAsync(cancellationToken);
            var images = await unitOfWork.Repository<ProductImage>().Query().Where(item => ids.Contains(item.ProductId) && item.IsPrimary)
                .Select(item => item.ProductId).ToArrayAsync(cancellationToken);
            for (var index = 0; index < products.Length; index++)
            {
                var product = products[index];
                var record = records[index];
                record["categoryName"] = categories.GetValueOrDefault(product.CategoryId, string.Empty);
                record["brandName"] = product.BrandId is { } brandId ? brands.GetValueOrDefault(brandId, string.Empty) : string.Empty;
                record["unitName"] = units.GetValueOrDefault(product.UnitId, string.Empty);
                var productBalances = balances.Where(item => item.ProductId == product.Id).ToArray();
                record["currentStock"] = productBalances.Length == 0 ? product.OpeningStock : productBalances.Sum(item => item.Quantity);
                if (images.Contains(product.Id))
                    record["imageUrl"] = $"/api/products/{product.Id}/image";
            }
        }
        else if (typeof(TEntity) == typeof(Subcategory))
        {
            var subcategories = entities.Cast<Subcategory>().ToArray();
            var categoryIds = subcategories.Select(item => item.CategoryId).Distinct().ToArray();
            var names = await unitOfWork.Repository<Category>().Query().Where(item => categoryIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            for (var index = 0; index < subcategories.Length; index++)
                records[index]["categoryName"] = names.GetValueOrDefault(subcategories[index].CategoryId, string.Empty);
        }
        else if (typeof(TEntity) == typeof(Brand))
        {
            var brands = entities.Cast<Brand>().ToArray();
            var brandIds = brands.Select(item => item.Id).ToArray();
            var mappings = await unitOfWork.Repository<BrandCategory>().Query()
                .Where(item => brandIds.Contains(item.BrandId))
                .ToListAsync(cancellationToken);
            for (var index = 0; index < brands.Length; index++)
                records[index]["categoryIds"] = mappings.Where(item => item.BrandId == brands[index].Id)
                    .Select(item => item.CategoryId).ToArray();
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
            for (var index = 0; index < users.Length; index++)
            {
                var assigned = roles.Where(item => item.UserId == users[index].Id).ToArray();
                records[index]["roleNames"] = string.Join(", ", assigned.Select(item => item.Name));
                records[index]["roleIds"] = assigned.Select(item => item.RoleId).ToArray();
            }
        }
        else if (typeof(TEntity) == typeof(Role))
        {
            var roles = entities.Cast<Role>().ToArray();
            var ids = roles.Select(item => item.Id).ToArray();
            var userLinks = await unitOfWork.Repository<UserRole>().Query().Where(item => ids.Contains(item.RoleId)).ToListAsync(cancellationToken);
            var permissionLinks = await unitOfWork.Repository<RolePermission>().Query().Where(item => ids.Contains(item.RoleId)).ToListAsync(cancellationToken);
            for (var index = 0; index < roles.Length; index++)
            {
                records[index]["userCount"] = userLinks.Count(item => item.RoleId == roles[index].Id);
                records[index]["permissionCount"] = permissionLinks.Count(item => item.RoleId == roles[index].Id);
                records[index]["permissionIds"] = permissionLinks.Where(item => item.RoleId == roles[index].Id).Select(item => item.PermissionId).ToArray();
            }
        }
        else if (typeof(TEntity) == typeof(Supplier))
        {
            var suppliers = entities.Cast<Supplier>().ToArray();
            var ids = suppliers.Select(item => item.Id).ToArray();
            var invoices = await unitOfWork.Repository<PurchaseInvoice>().Query().Where(item => ids.Contains(item.SupplierId)).ToListAsync(cancellationToken);
            var allocations = await (from payment in unitOfWork.Repository<SupplierPayment>().Query()
                                     join allocation in unitOfWork.Repository<SupplierPaymentAllocation>().Query() on payment.Id equals allocation.SupplierPaymentId
                                     where ids.Contains(payment.SupplierId)
                                     select new { payment.SupplierId, allocation.Amount }).ToListAsync(cancellationToken);
            var returns = await (from invoice in unitOfWork.Repository<PurchaseInvoice>().Query()
                                 join returned in unitOfWork.Repository<PurchaseReturn>().Query() on invoice.Id equals returned.PurchaseInvoiceId
                                 where ids.Contains(invoice.SupplierId)
                                 select new { invoice.SupplierId, returned.TotalAmount }).ToListAsync(cancellationToken);
            for (var index = 0; index < suppliers.Length; index++)
                records[index]["outstanding"] = invoices.Where(item => item.SupplierId == suppliers[index].Id).Sum(item => item.TotalAmount) -
                    allocations.Where(item => item.SupplierId == suppliers[index].Id).Sum(item => item.Amount) -
                    returns.Where(item => item.SupplierId == suppliers[index].Id).Sum(item => item.TotalAmount);
        }
        else if (typeof(TEntity) == typeof(Customer))
        {
            var customers = entities.Cast<Customer>().ToArray();
            var ids = customers.Select(item => item.Id).ToArray();
            var invoices = await unitOfWork.Repository<SalesInvoice>().Query().Where(item => item.CustomerId.HasValue && ids.Contains(item.CustomerId.Value)).ToListAsync(cancellationToken);
            var allocations = await (from payment in unitOfWork.Repository<CustomerPayment>().Query()
                                     join allocation in unitOfWork.Repository<CustomerPaymentAllocation>().Query() on payment.Id equals allocation.CustomerPaymentId
                                     where ids.Contains(payment.CustomerId)
                                     select new { payment.CustomerId, allocation.Amount }).ToListAsync(cancellationToken);
            var returns = await (from invoice in unitOfWork.Repository<SalesInvoice>().Query()
                                 join returned in unitOfWork.Repository<SalesReturn>().Query() on invoice.Id equals returned.SalesInvoiceId
                                 where invoice.CustomerId.HasValue && ids.Contains(invoice.CustomerId.Value)
                                 select new { CustomerId = invoice.CustomerId!.Value, returned.TotalAmount }).ToListAsync(cancellationToken);
            for (var index = 0; index < customers.Length; index++)
                records[index]["outstanding"] = invoices.Where(item => item.CustomerId == customers[index].Id).Sum(item => item.TotalAmount) -
                    allocations.Where(item => item.CustomerId == customers[index].Id).Sum(item => item.Amount) -
                    returns.Where(item => item.CustomerId == customers[index].Id).Sum(item => item.TotalAmount);
        }
    }
}
