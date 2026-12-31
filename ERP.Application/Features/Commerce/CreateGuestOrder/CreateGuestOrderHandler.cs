namespace ERP.Application.Features.Commerce;

public sealed class CreateGuestOrderHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateGuestOrderCommand, OperationResult<GuestOrderReceipt>>
{
    /// <summary>Creates a guest order and returns its receipt.</summary>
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
