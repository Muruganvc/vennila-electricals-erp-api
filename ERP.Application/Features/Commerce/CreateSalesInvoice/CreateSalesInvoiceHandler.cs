namespace ERP.Application.Features.Commerce;

public sealed class CreateSalesInvoiceHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateSalesInvoiceCommand, OperationResult<SalesInvoiceCreatedRecord>>
{
    /// <summary>Creates a sales invoice and returns its generated invoice details.</summary>
    public async Task<OperationResult<SalesInvoiceCreatedRecord>> Handle(
        CreateSalesInvoiceCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var productIds = request.Lines.Where(line => line.ProductId.HasValue).Select(line => line.ProductId.GetValueOrDefault());
        var productResult = await LoadProducts(unitOfWork, productIds, cancellationToken);
        if (!productResult.IsSuccess)
            return OperationResult<SalesInvoiceCreatedRecord>.FromFailure(productResult);
        var products = productResult.Value!;
        var brands = await LoadBrands(unitOfWork, products.Values.Select(product => product.BrandId), cancellationToken);
        var locationResult = await PrimaryLocation(unitOfWork, cancellationToken);
        if (!locationResult.IsSuccess)
            return OperationResult<SalesInvoiceCreatedRecord>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var totals = InvoiceCalculations.Calculate(request.Lines.Select(line => (line.Quantity, line.SellingPrice, line.DiscountPercentage, line.GstPercentage)));
        var paymentResult = InvoicePaymentRules.ValidatePayment(request.PaidAmount, totals.Total);
        if (!paymentResult.IsSuccess)
            return OperationResult<SalesInvoiceCreatedRecord>.FromFailure(paymentResult);
        if (request.Lines.Any(line => !line.ProductId.HasValue && string.IsNullOrWhiteSpace(line.ProductName)))
            return OperationResult<SalesInvoiceCreatedRecord>.ValidationFailure(
                "A name is required for a free-text sales item.");

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var customer = request.CustomerId is { } customerId
                ? await unitOfWork.Repository<Customer>().FindAsync(token, customerId)
                : null;
            if (request.CustomerId is null)
            {
                var customerResult = await ResolveCustomer(unitOfWork, request, token);
                if (!customerResult.IsSuccess)
                    return OperationResult<SalesInvoiceCreatedRecord>.FromFailure(customerResult);
                customer = customerResult.Value;
            }
            if (customer is null)
                return OperationResult<SalesInvoiceCreatedRecord>.ValidationFailure("The selected customer does not exist.");

            if (customer.Id == 0)
            {
                var customerRepository = unitOfWork.Repository<Customer>();
                var generateCodeFromId = customer.Code.StartsWith("TMP-", StringComparison.Ordinal);
                await customerRepository.AddAsync(customer, token);
                await unitOfWork.SaveChangesAsync(token);
                if (generateCodeFromId)
                {
                    customer.Code = await GenerateCustomerCode(customerRepository, customer.Id, token);
                    customerRepository.Update(customer);
                    await unitOfWork.SaveChangesAsync(token);
                }
            }
            var invoice = new SalesInvoice
            {
                InvoiceNumber = await NextNumber(unitOfWork, "Sales", "SAL", token),
                CustomerId = customer.Id,
                InvoiceDate = request.InvoiceDate,
                Status = "Posted",
                Subtotal = totals.Subtotal,
                DiscountAmount = totals.Discount,
                TaxAmount = totals.Tax,
                TotalAmount = totals.Total,
                Notes = request.Notes
            };
            await unitOfWork.Repository<SalesInvoice>().AddAsync(invoice, token);
            await unitOfWork.SaveChangesAsync(token);

            var lines = request.Lines.Select((line, index) =>
            {
                var product = line.ProductId is { } productId ? products[productId] : null;
                var amount = InvoiceCalculations.Calculate([(line.Quantity, line.SellingPrice, line.DiscountPercentage, line.GstPercentage)]);
                return new SalesInvoiceLine
                {
                    SalesInvoiceId = invoice.Id,
                    LineNumber = index + 1,
                    ProductId = product?.Id,
                    ProductCodeSnapshot = product?.ProductCode ?? string.Empty,
                    ProductNameSnapshot = product?.ProductName ?? line.ProductName!.Trim(),
                    QuantityUnitSnapshot = product is null && !string.IsNullOrWhiteSpace(line.QuantityUnit)
                        ? line.QuantityUnit.Trim() : null,
                    HsnCodeSnapshot = product?.HsnCode,
                    Quantity = line.Quantity,
                    SellingPrice = line.SellingPrice,
                    DiscountPercentage = line.DiscountPercentage,
                    DiscountAmount = amount.Discount,
                    GstPercentage = line.GstPercentage,
                    TaxAmount = amount.Tax,
                    LineTotal = amount.Total
                };
            }).ToArray();
            await unitOfWork.Repository<SalesInvoiceLine>().AddRangeAsync(lines, token);
            var stockChanges = request.Lines
                .Where(line => line.ProductId.HasValue)
                .Select(line => (line.ProductId.GetValueOrDefault(), -line.Quantity));
            var stockResult = await ApplyStockChanges(
                unitOfWork, products, stockChanges, location.Id, "Sale", invoice.Id, invoice.InvoiceNumber, token);
            if (!stockResult.IsSuccess)
                return OperationResult<SalesInvoiceCreatedRecord>.FromFailure(stockResult);
            if (request.PaidAmount > 0)
                await AddCustomerPayment(unitOfWork, customer.Id, invoice.Id, request.PaidAmount, request.PaymentMethod, DateTimeOffset.UtcNow, token);
            await unitOfWork.SaveChangesAsync(token);
            var record = InvoiceRecord(invoice.Id, invoice.InvoiceNumber, customer.Name, invoice.InvoiceDate, totals, request.PaidAmount, request.PaymentMethod, lines, products, brands, customer.Phone);
            return OperationResult<SalesInvoiceCreatedRecord>.Success(record);
        }, cancellationToken);
    }

    private static async Task<string> GenerateCustomerCode(
        IRepository<Customer> repository,
        long customerId,
        CancellationToken cancellationToken)
    {
        var suffix = 0;
        var code = $"CUS-{customerId}";
        while (await repository.Query().AnyAsync(
            item => item.Id != customerId && item.Code == code, cancellationToken))
        {
            suffix++;
            code = $"CUS-{customerId}-{suffix}";
        }
        return code;
    }

    private static async Task<OperationResult<Customer>> ResolveCustomer(
        IUnitOfWork unitOfWork,
        CreateSalesInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var name = string.IsNullOrWhiteSpace(request.CustomerName) ? null : request.CustomerName.Trim();
        var phone = string.IsNullOrWhiteSpace(request.CustomerPhone) ? null : request.CustomerPhone.Trim();
        var email = string.IsNullOrWhiteSpace(request.CustomerEmail) ? null : request.CustomerEmail.Trim();
        var address = string.IsNullOrWhiteSpace(request.CustomerAddress) ? null : request.CustomerAddress.Trim();

        if (name is null && phone is null && email is null && address is null)
        {
            var walkIn = await unitOfWork.Repository<Customer>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(item => item.Code == "WALK-IN", cancellationToken)
                ?? new Customer { Code = "WALK-IN", Name = "Walk-in Customer", IsActive = true };
            return OperationResult<Customer>.Success(walkIn);
        }

        if (phone is null && email is null)
            return OperationResult<Customer>.ValidationFailure(
                "Enter a customer phone number or email address to find or create a customer.");

        var normalizedPhone = phone is null ? null : NormalizePhone(phone);
        if (normalizedPhone is { Length: 0 })
            normalizedPhone = null;
        var normalizedEmail = email?.ToLowerInvariant();
        var candidates = await unitOfWork.Repository<Customer>().Query(asNoTracking: false)
            .Where(item =>
                (normalizedPhone != null && item.Phone != null &&
                    item.Phone.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "")
                        .Replace("+", "").Replace(".", "").Replace("/", "") == normalizedPhone) ||
                (normalizedEmail != null && item.Email != null && item.Email.ToLower() == normalizedEmail))
            .ToListAsync(cancellationToken);
        var matches = candidates.DistinctBy(item => item.Id).ToArray();

        if (matches.Length > 1)
            return OperationResult<Customer>.ValidationFailure(
                "The phone number and email match different customers. Verify the customer details.");

        if (matches.Length == 1)
        {
            var customer = matches[0];
            if (!customer.IsActive)
                return OperationResult<Customer>.ValidationFailure("The matching customer is inactive.");
            if (name is not null && !string.Equals(customer.Name, name, StringComparison.Ordinal))
            {
                customer.Name = name;
                unitOfWork.Repository<Customer>().Update(customer);
            }
            return OperationResult<Customer>.Success(customer);
        }

        if (name is null)
            return OperationResult<Customer>.ValidationFailure(
                "No customer matched that phone or email. Enter the customer name to create a new customer.");

        return OperationResult<Customer>.Success(new Customer
        {
            Code = $"TMP-{Guid.NewGuid():N}",
            Name = name,
            Phone = phone,
            Email = email,
            Address = address,
            IsActive = true
        });
    }

    private static string NormalizePhone(string phone) => new([.. phone.Where(char.IsDigit)]);

    internal static async Task<OperationResult<Dictionary<long, Product>>> LoadProducts(
        IUnitOfWork unitOfWork, IEnumerable<long> productIds, CancellationToken token)
    {
        var ids = productIds.Distinct().ToArray();
        var products = await unitOfWork.Repository<Product>().Query().Where(item => ids.Contains(item.Id) && item.IsActive).ToDictionaryAsync(item => item.Id, token);
        if (products.Count != ids.Length)
            return OperationResult<Dictionary<long, Product>>.ValidationFailure(
                "One or more selected products are missing or inactive.");
        return OperationResult<Dictionary<long, Product>>.Success(products);
    }

    internal static async Task<Dictionary<long, Brand>> LoadBrands(IUnitOfWork unitOfWork, IEnumerable<long?> brandIds, CancellationToken token)
    {
        var ids = brandIds.Where(id => id.HasValue).Select(id => id.GetValueOrDefault()).Distinct().ToArray();
        if (ids.Length == 0)
            return new Dictionary<long, Brand>();
        return await unitOfWork.Repository<Brand>().Query().Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, token);
    }

    internal static async Task<OperationResult<StockLocation>> PrimaryLocation(
        IUnitOfWork unitOfWork, CancellationToken token)
    {
        var location = await unitOfWork.Repository<StockLocation>().Query().Where(item => item.IsActive)
            .OrderBy(item => item.Id).FirstOrDefaultAsync(token);
        return location is null
            ? OperationResult<StockLocation>.ValidationFailure(
                "Create an active stock location before posting an invoice.")
            : OperationResult<StockLocation>.Success(location);
    }

    internal static async Task<OperationResult<bool>> ApplyStockChanges(IUnitOfWork unitOfWork, IReadOnlyDictionary<long, Product> products,
        IEnumerable<(long ProductId, decimal Delta)> changes, long locationId, string movementType, long referenceId,
        string referenceNumber, CancellationToken token)
    {
        var balances = unitOfWork.Repository<StockBalance>();
        var movements = unitOfWork.Repository<StockMovement>();
        var primaryLocationId = await unitOfWork.Repository<StockLocation>().Query()
            .Where(item => item.IsActive).OrderBy(item => item.Id).Select(item => item.Id).FirstOrDefaultAsync(token);
        foreach (var grouped in changes.GroupBy(item => item.ProductId))
        {
            var delta = grouped.Sum(item => item.Delta);
            var balance = await balances.Query(asNoTracking: false).FirstOrDefaultAsync(
                item => item.ProductId == grouped.Key && item.StockLocationId == locationId, token);
            var product = products[grouped.Key];
            var openingStock = balance is null && locationId == primaryLocationId ? product.OpeningStock : 0m;
            var previous = balance?.Quantity ?? openingStock;
            var next = previous + delta;
            if (next < 0)
                return OperationResult<bool>.ValidationFailure($"There is not enough stock for {product.ProductName}.");
            if (balance is null)
                await balances.AddAsync(new StockBalance { ProductId = grouped.Key, StockLocationId = locationId, Quantity = next }, token);
            else
            {
                balance.Quantity = next;
                balances.Update(balance);
            }
            if (openingStock > 0)
                await movements.AddAsync(new StockMovement
                {
                    ProductId = grouped.Key,
                    StockLocationId = locationId,
                    MovementType = "Opening",
                    QuantityIn = openingStock,
                    BalanceAfter = openingStock,
                    ReferenceType = "Opening",
                    ReferenceId = grouped.Key,
                    ReferenceNumber = $"OPEN-{grouped.Key}"
                }, token);
            await movements.AddAsync(new StockMovement
            {
                ProductId = grouped.Key,
                StockLocationId = locationId,
                MovementType = movementType,
                QuantityIn = delta > 0 ? delta : 0,
                QuantityOut = delta < 0 ? Math.Abs(delta) : 0,
                BalanceAfter = next,
                ReferenceType = movementType,
                ReferenceId = referenceId,
                ReferenceNumber = referenceNumber
            }, token);
        }
        return OperationResult<bool>.Success(true);
    }

    internal static async Task AddCustomerPayment(IUnitOfWork unitOfWork, long customerId, long invoiceId, decimal amount,
        string method, DateTimeOffset paidAt, CancellationToken token)
    {
        var payment = new CustomerPayment
        {
            PaymentNumber = $"CP-{Guid.NewGuid():N}"[..19],
            CustomerId = customerId,
            Amount = amount,
            PaymentMethod = method,
            PaidAt = paidAt
        };
        await unitOfWork.Repository<CustomerPayment>().AddAsync(payment, token);
        await unitOfWork.SaveChangesAsync(token);
        await unitOfWork.Repository<CustomerPaymentAllocation>().AddAsync(new CustomerPaymentAllocation
        {
            CustomerPaymentId = payment.Id,
            SalesInvoiceId = invoiceId,
            Amount = amount
        }, token);
    }

    internal static DateTimeOffset PaymentDateAtUtcMidnight(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    internal static SalesInvoiceCreatedRecord InvoiceRecord(long id, string number, string party, DateOnly date,
        (decimal Subtotal, decimal Discount, decimal Tax, decimal Total) totals, decimal paid, string method,
        IReadOnlyList<SalesInvoiceLine> salesLines, IReadOnlyDictionary<long, Product> products,
        IReadOnlyDictionary<long, Brand> brands, string? customerPhone) =>
        new(
            id,
            number,
            party,
            party,
            party,
            date,
            totals.Subtotal,
            totals.Discount,
            totals.Tax,
            totals.Total,
            paid,
            totals.Total - paid,
            InvoicePaymentRules.PaymentStatus(paid, totals.Total),
            method,
            salesLines.Select(line =>
            {
                var product = line.ProductId is { } productId ? products.GetValueOrDefault(productId) : null;
                var brand = product?.BrandId is { } brandId ? brands.GetValueOrDefault(brandId) : null;
                return new SalesInvoiceLineRecord(
                    line.ProductId,
                    line.ProductNameSnapshot,
                    line.QuantityUnitSnapshot,
                    product?.BrandId,
                    brand?.Name,
                    brand?.CompanyName,
                    line.Quantity,
                    line.SellingPrice,
                    line.SellingPrice,
                    line.DiscountPercentage,
                    line.GstPercentage,
                    line.TaxAmount);
            }).ToArray(),
            customerPhone);

    internal static async Task<string> NextNumber(IUnitOfWork unitOfWork, string documentType, string fallbackPrefix, CancellationToken token)
    {
        var profile = await unitOfWork.Repository<CompanyProfile>().Query().FirstOrDefaultAsync(item => item.IsSingleton, token);
        var configuredPrefix = profile?.InvoicePrefix;
        var prefix = string.IsNullOrWhiteSpace(configuredPrefix) ? fallbackPrefix : configuredPrefix.Trim();
        var sequence = await unitOfWork.NextInvoiceSequenceAsync(documentType, prefix, token);
        return $"{prefix}-{sequence:D6}";
    }
}
