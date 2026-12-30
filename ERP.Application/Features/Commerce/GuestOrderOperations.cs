using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace ERP.Application.Features.Commerce;

public sealed record StorefrontProduct(
    long Id,
    string ProductCode,
    string ProductName,
    string? BrandName,
    string? CompanyName,
    string? Description,
    decimal SellingPrice,
    decimal GstPercentage,
    bool IsAvailable,
    string? ImageUrl);

public sealed record GuestOrderLineInput(long ProductId, decimal Quantity);
public sealed record CreateGuestOrderRequest(string CustomerName, string CustomerPhone, IReadOnlyList<GuestOrderLineInput> Lines);
public sealed record GuestOrderReceipt(long Id, string OrderNumber, decimal TotalAmount);
public sealed record GuestOrderLineRecord(long ProductId, string ProductName, decimal Quantity, decimal SellingPrice, decimal LineTotal);
public sealed record GuestOrderRecord(
    long Id,
    string OrderNumber,
    string CustomerName,
    string CustomerPhone,
    string Status,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    IReadOnlyList<GuestOrderLineRecord> Lines);

public sealed record StorefrontProductsQuery(PageQuery Page) : IRequest<OperationResult<PageResult<StorefrontProduct>>>;
public sealed record CreateGuestOrderCommand(CreateGuestOrderRequest Request) : IRequest<OperationResult<GuestOrderReceipt>>;
public sealed record GuestOrdersQuery(PageQuery Page) : IRequest<OperationResult<PageResult<GuestOrderRecord>>>;
public sealed record PendingGuestOrderCountQuery : IRequest<OperationResult<int>>;
public sealed record ReviewGuestOrderCommand(long Id) : IRequest<OperationResult<bool>>;

public sealed class StorefrontProductsQueryValidator : AbstractValidator<StorefrontProductsQuery>
{
    public StorefrontProductsQueryValidator()
    {
        RuleFor(query => query.Page.Page).InclusiveBetween(1, 100000);
        RuleFor(query => query.Page.PageSize).InclusiveBetween(1, 48);
        RuleFor(query => query.Page.Search).MaximumLength(100);
    }
}

public sealed class CreateGuestOrderValidator : AbstractValidator<CreateGuestOrderCommand>
{
    public CreateGuestOrderValidator()
    {
        RuleFor(command => command.Request.CustomerName).NotEmpty().MaximumLength(200);
        RuleFor(command => command.Request.CustomerPhone)
            .NotEmpty()
            .MaximumLength(32)
            .Matches(@"^[+\d\s()./-]{7,32}$")
            .Must(phone => phone.Count(char.IsDigit) >= 7)
            .WithMessage("Enter a valid phone number with at least seven digits.");
        RuleFor(command => command.Request.Lines)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .NotEmpty()
            .Must(lines => lines.Count <= 20)
            .WithMessage("An order can contain up to 20 different products.")
            .Must(lines => lines.Select(line => line.ProductId).Distinct().Count() == lines.Count)
            .WithMessage("Each product can only appear once in an order.");
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).GreaterThan(0);
            line.RuleFor(item => item.Quantity)
                .GreaterThan(0)
                .LessThanOrEqualTo(10000)
                .Must(quantity => decimal.Round(quantity, 4) == quantity)
                .WithMessage("Quantity can have up to four decimal places.");
        });
    }
}

public sealed class StorefrontProductsQueryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<StorefrontProductsQuery, OperationResult<PageResult<StorefrontProduct>>>
{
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

public sealed class CreateGuestOrderHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateGuestOrderCommand, OperationResult<GuestOrderReceipt>>
{
    public Task<OperationResult<GuestOrderReceipt>> Handle(
        CreateGuestOrderCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        return unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var productIds = request.Lines.Select(line => line.ProductId).Distinct().ToArray();
            var products = await unitOfWork.Repository<Product>().Query()
                .Where(product => productIds.Contains(product.Id) && product.IsActive)
                .ToDictionaryAsync(product => product.Id, token);
            if (products.Count != productIds.Length)
                return OperationResult<GuestOrderReceipt>.ValidationFailure(
                    "One or more selected products are unavailable. Refresh the catalog and try again.");

            var balances = await unitOfWork.Repository<StockBalance>().Query()
                .Where(balance => productIds.Contains(balance.ProductId))
                .ToListAsync(token);
            var balancesByProduct = balances.GroupBy(balance => balance.ProductId)
                .ToDictionary(group => group.Key, group => group.Sum(balance => balance.Quantity));
            foreach (var line in request.Lines)
            {
                var product = products[line.ProductId];
                var available = balancesByProduct.TryGetValue(product.Id, out var quantity) ? quantity : product.OpeningStock;
                if (line.Quantity > available)
                    return OperationResult<GuestOrderReceipt>.ValidationFailure(
                        $"Only {available:0.####} of {product.ProductName} are currently available.");
            }

            var orderLines = request.Lines.Select((line, index) =>
            {
                var product = products[line.ProductId];
                var subtotal = decimal.Round(line.Quantity * product.SellingPrice, 4, MidpointRounding.AwayFromZero);
                var tax = decimal.Round(subtotal * product.GstPercentage / 100m, 4, MidpointRounding.AwayFromZero);
                return new GuestOrderLine
                {
                    LineNumber = index + 1,
                    ProductId = product.Id,
                    ProductCodeSnapshot = product.ProductCode,
                    ProductNameSnapshot = product.ProductName,
                    Quantity = line.Quantity,
                    SellingPrice = product.SellingPrice,
                    GstPercentage = product.GstPercentage,
                    TaxAmount = tax,
                    LineTotal = subtotal + tax
                };
            }).ToArray();
            var orderSubtotal = orderLines.Sum(line => decimal.Round(line.Quantity * line.SellingPrice, 4, MidpointRounding.AwayFromZero));
            var taxAmount = orderLines.Sum(line => line.TaxAmount);
            const decimal maximumAmount = 999999999999999.9999m;
            if (orderSubtotal > maximumAmount || taxAmount > maximumAmount || orderSubtotal + taxAmount > maximumAmount ||
                orderLines.Any(line => line.LineTotal > maximumAmount))
                return OperationResult<GuestOrderReceipt>.ValidationFailure(
                    "The requested order total exceeds the supported amount.");
            var order = new GuestOrder
            {
                OrderNumber = $"WEB-{DateTimeOffset.UtcNow:yyMMddHHmmss}-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..8].ToUpperInvariant()}",
                CustomerName = request.CustomerName.Trim(),
                CustomerPhone = request.CustomerPhone.Trim(),
                Status = "Pending",
                Subtotal = orderSubtotal,
                TaxAmount = taxAmount,
                TotalAmount = orderSubtotal + taxAmount
            };

            await unitOfWork.Repository<GuestOrder>().AddAsync(order, token);
            await unitOfWork.SaveChangesAsync(token);
            foreach (var line in orderLines)
                line.GuestOrderId = order.Id;
            await unitOfWork.Repository<GuestOrderLine>().AddRangeAsync(orderLines, token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<GuestOrderReceipt>.Success(
                new GuestOrderReceipt(order.Id, order.OrderNumber, order.TotalAmount));
        }, cancellationToken);
    }
}

public sealed class GuestOrdersQueryHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<GuestOrdersQuery, OperationResult<PageResult<GuestOrderRecord>>>
{
    public async Task<OperationResult<PageResult<GuestOrderRecord>>> Handle(
        GuestOrdersQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Clamp(query.Page.Page, 1, 1000000);
        var pageSize = Math.Clamp(query.Page.PageSize, 1, 100);
        var orders = unitOfWork.Repository<GuestOrder>().Query();
        var totalCount = await orders.CountAsync(cancellationToken);
        var pageOrders = await orders.OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var orderIds = pageOrders.Select(order => order.Id).ToArray();
        var lines = await unitOfWork.Repository<GuestOrderLine>().Query()
            .Where(line => orderIds.Contains(line.GuestOrderId))
            .OrderBy(line => line.LineNumber)
            .ToListAsync(cancellationToken);
        var linesByOrder = lines.GroupBy(line => line.GuestOrderId).ToDictionary(group => group.Key, group => group);
        var items = pageOrders.Select(order => new GuestOrderRecord(
            order.Id,
            order.OrderNumber,
            order.CustomerName,
            order.CustomerPhone,
            order.Status,
            order.CreatedAt,
            order.TotalAmount,
            linesByOrder.TryGetValue(order.Id, out var orderLines)
                ? orderLines.Select(line => new GuestOrderLineRecord(line.ProductId, line.ProductNameSnapshot, line.Quantity, line.SellingPrice, line.LineTotal)).ToArray()
                : []))
            .ToArray();
        return OperationResult<PageResult<GuestOrderRecord>>.Success(
            new PageResult<GuestOrderRecord>(items, totalCount, page, pageSize));
    }
}

public sealed class PendingGuestOrderCountHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<PendingGuestOrderCountQuery, OperationResult<int>>
{
    public async Task<OperationResult<int>> Handle(PendingGuestOrderCountQuery query, CancellationToken cancellationToken) =>
        OperationResult<int>.Success(await unitOfWork.Repository<GuestOrder>().Query()
            .CountAsync(order => order.Status == "Pending", cancellationToken));
}

public sealed class ReviewGuestOrderHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<ReviewGuestOrderCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(ReviewGuestOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await unitOfWork.Repository<GuestOrder>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken);
        if (order is null)
            return OperationResult<bool>.Success(false);
        if (order.Status == "Pending")
        {
            order.Status = "Reviewed";
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return OperationResult<bool>.Success(true);
    }
}
