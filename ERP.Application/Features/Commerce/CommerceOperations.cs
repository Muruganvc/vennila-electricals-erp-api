using System.Globalization;
using System.Linq.Expressions;
using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Application.Features.Records;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Commerce;

public sealed record SalesLineInput(long? ProductId, decimal Quantity, decimal SellingPrice, decimal DiscountPercentage, decimal GstPercentage, string? ProductName = null, string? QuantityUnit = null);
public sealed record PurchaseLineInput(long ProductId, decimal Quantity, decimal PurchaseRate, decimal DiscountPercentage, decimal GstPercentage);
public sealed record CreateSalesInvoiceRequest(
    long? CustomerId,
    DateOnly InvoiceDate,
    IReadOnlyList<SalesLineInput> Lines,
    decimal PaidAmount,
    string PaymentMethod,
    string? Notes,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? CustomerEmail = null,
    string? CustomerAddress = null);
public sealed record CreatePurchaseInvoiceRequest(long SupplierId, DateOnly InvoiceDate, string SupplierInvoiceNumber, IReadOnlyList<PurchaseLineInput> Lines, decimal PaidAmount, string PaymentMethod, string? Notes);
public sealed record CreateSalesInvoiceCommand(CreateSalesInvoiceRequest Request)
    : IRequest<OperationResult<Dictionary<string, object?>>>;
public sealed record CreatePurchaseInvoiceCommand(CreatePurchaseInvoiceRequest Request)
    : IRequest<OperationResult<Dictionary<string, object?>>>;
public sealed record ReturnLineInput(long ProductId, decimal Quantity, string Reason);
public sealed record SalesReturnRequest(long SalesId, IReadOnlyList<ReturnLineInput> Lines);
public sealed record PurchaseReturnRequest(long PurchaseId, IReadOnlyList<ReturnLineInput> Lines);
public sealed record CreateSalesReturnCommand(SalesReturnRequest Request) : IRequest<OperationResult<bool>>;
public sealed record CreatePurchaseReturnCommand(PurchaseReturnRequest Request) : IRequest<OperationResult<bool>>;
public sealed record CustomerPaymentRequest(long CustomerId, long SalesId, decimal Amount, string Method, DateOnly PaidAt);
public sealed record SupplierPaymentRequest(long SupplierId, long PurchaseId, decimal Amount, string Method, DateOnly PaidAt);
public sealed record RecordCustomerPaymentCommand(CustomerPaymentRequest Request) : IRequest<OperationResult<bool>>;
public sealed record RecordSupplierPaymentCommand(SupplierPaymentRequest Request) : IRequest<OperationResult<bool>>;
public sealed record InvoiceListQuery(PageQuery Page, bool Sales)
    : IRequest<OperationResult<PageResult<Dictionary<string, object?>>>>;
public sealed record InvoiceDetailQuery(long Id, bool Sales)
    : IRequest<OperationResult<Dictionary<string, object?>?>>;
public sealed record DocumentListQuery(PageQuery Page, string Kind)
    : IRequest<OperationResult<PageResult<Dictionary<string, object?>>>>;

public sealed class CreateSalesInvoiceValidator : AbstractValidator<CreateSalesInvoiceCommand>
{
    public CreateSalesInvoiceValidator()
    {
        RuleFor(command => command.Request.InvoiceDate).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).GreaterThan(0).When(item => item.ProductId.HasValue);
            line.RuleFor(item => item.ProductName).NotEmpty().MaximumLength(200).When(item => !item.ProductId.HasValue);
            line.RuleFor(item => item.QuantityUnit).MaximumLength(16).When(item => !item.ProductId.HasValue);
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.SellingPrice).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.DiscountPercentage).InclusiveBetween(0, 100);
            line.RuleFor(item => item.GstPercentage).InclusiveBetween(0, 100);
        });
        RuleFor(command => command.Request.PaidAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Request.PaymentMethod).Must(IsPaymentMethod);
        RuleFor(command => command.Request.Notes).MaximumLength(2000);
        RuleFor(command => command.Request.CustomerName).MaximumLength(200);
        RuleFor(command => command.Request.CustomerPhone)
            .MaximumLength(32)
            .Matches(@"^[+\d\s()./-]{7,32}$")
            .When(command => !string.IsNullOrWhiteSpace(command.Request.CustomerPhone));
        RuleFor(command => command.Request.CustomerPhone)
            .Must(phone => string.IsNullOrWhiteSpace(phone) || phone.Count(char.IsDigit) >= 7)
            .WithMessage("Customer phone must contain at least seven digits.");
        RuleFor(command => command.Request.CustomerEmail)
            .MaximumLength(320)
            .EmailAddress()
            .When(command => !string.IsNullOrWhiteSpace(command.Request.CustomerEmail));
        RuleFor(command => command.Request.CustomerAddress).MaximumLength(1000);
    }

    internal static bool IsPaymentMethod(string method) =>
        new[] { "Cash", "UPI", "Card", "Bank Transfer", "Credit" }.Contains(method, StringComparer.OrdinalIgnoreCase);
}

public sealed class CreatePurchaseInvoiceValidator : AbstractValidator<CreatePurchaseInvoiceCommand>
{
    public CreatePurchaseInvoiceValidator()
    {
        RuleFor(command => command.Request.SupplierId).NotEmpty();
        RuleFor(command => command.Request.InvoiceDate).NotEmpty();
        RuleFor(command => command.Request.SupplierInvoiceNumber).MaximumLength(80);
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.PurchaseRate).GreaterThanOrEqualTo(0);
            line.RuleFor(item => item.DiscountPercentage).InclusiveBetween(0, 100);
            line.RuleFor(item => item.GstPercentage).InclusiveBetween(0, 100);
        });
        RuleFor(command => command.Request.PaidAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Request.PaymentMethod).Must(CreateSalesInvoiceValidator.IsPaymentMethod);
        RuleFor(command => command.Request.Notes).MaximumLength(2000);
    }
}

public sealed class CreateSalesReturnValidator : AbstractValidator<CreateSalesReturnCommand>
{
    public CreateSalesReturnValidator()
    {
        RuleFor(command => command.Request.SalesId).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.Reason).NotEmpty().MaximumLength(1000);
        });
    }
}

public sealed class CreatePurchaseReturnValidator : AbstractValidator<CreatePurchaseReturnCommand>
{
    public CreatePurchaseReturnValidator()
    {
        RuleFor(command => command.Request.PurchaseId).NotEmpty();
        RuleFor(command => command.Request.Lines).NotEmpty();
        RuleForEach(command => command.Request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId).NotEmpty();
            line.RuleFor(item => item.Quantity).GreaterThan(0);
            line.RuleFor(item => item.Reason).NotEmpty().MaximumLength(1000);
        });
    }
}

public sealed class CustomerPaymentValidator : AbstractValidator<RecordCustomerPaymentCommand>
{
    public CustomerPaymentValidator()
    {
        RuleFor(command => command.Request.CustomerId).NotEmpty();
        RuleFor(command => command.Request.SalesId).NotEmpty();
        RuleFor(command => command.Request.Amount).GreaterThan(0);
        RuleFor(command => command.Request.Method).Must(CreateSalesInvoiceValidator.IsPaymentMethod);
    }
}

public sealed class SupplierPaymentValidator : AbstractValidator<RecordSupplierPaymentCommand>
{
    public SupplierPaymentValidator()
    {
        RuleFor(command => command.Request.SupplierId).NotEmpty();
        RuleFor(command => command.Request.PurchaseId).NotEmpty();
        RuleFor(command => command.Request.Amount).GreaterThan(0);
        RuleFor(command => command.Request.Method).Must(CreateSalesInvoiceValidator.IsPaymentMethod);
    }
}

public sealed class CreateSalesInvoiceHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateSalesInvoiceCommand, OperationResult<Dictionary<string, object?>>>
{
    public async Task<OperationResult<Dictionary<string, object?>>> Handle(
        CreateSalesInvoiceCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var productIds = request.Lines.Where(line => line.ProductId.HasValue).Select(line => line.ProductId.GetValueOrDefault());
        var productResult = await LoadProducts(unitOfWork, productIds, cancellationToken);
        if (!productResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(productResult);
        var products = productResult.Value!;
        var brands = await LoadBrands(unitOfWork, products.Values.Select(product => product.BrandId), cancellationToken);
        var locationResult = await PrimaryLocation(unitOfWork, cancellationToken);
        if (!locationResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var totals = Calculate(request.Lines.Select(line => (line.Quantity, line.SellingPrice, line.DiscountPercentage, line.GstPercentage)));
        var paymentResult = ValidatePayment(request.PaidAmount, totals.Total);
        if (!paymentResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(paymentResult);
        if (request.Lines.Any(line => !line.ProductId.HasValue && string.IsNullOrWhiteSpace(line.ProductName)))
            return OperationResult<Dictionary<string, object?>>.ValidationFailure(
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
                    return OperationResult<Dictionary<string, object?>>.FromFailure(customerResult);
                customer = customerResult.Value;
            }
            if (customer is null)
                return OperationResult<Dictionary<string, object?>>.ValidationFailure("The selected customer does not exist.");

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
                var amount = Calculate([(line.Quantity, line.SellingPrice, line.DiscountPercentage, line.GstPercentage)]);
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
                return OperationResult<Dictionary<string, object?>>.FromFailure(stockResult);
            if (request.PaidAmount > 0)
                await AddCustomerPayment(unitOfWork, customer.Id, invoice.Id, request.PaidAmount, request.PaymentMethod, DateTimeOffset.UtcNow, token);
            await unitOfWork.SaveChangesAsync(token);
            var record = InvoiceRecord(invoice.Id, invoice.InvoiceNumber, customer.Name, invoice.InvoiceDate, totals, request.PaidAmount, request.PaymentMethod, lines, products, brands);
            record["customerPhone"] = customer.Phone;
            return OperationResult<Dictionary<string, object?>>.Success(record);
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

    internal static (decimal Subtotal, decimal Discount, decimal Tax, decimal Total) Calculate(IEnumerable<(decimal Quantity, decimal Rate, decimal DiscountPercentage, decimal GstPercentage)> lines)
    {
        decimal subtotal = 0, discount = 0, tax = 0;
        foreach (var line in lines)
        {
            var gross = line.Quantity * line.Rate;
            var lineDiscount = gross * line.DiscountPercentage / 100m;
            subtotal += gross;
            discount += lineDiscount;
            tax += (gross - lineDiscount) * line.GstPercentage / 100m;
        }
        subtotal = Money(subtotal); discount = Money(discount); tax = Money(tax);
        return (subtotal, discount, tax, Money(subtotal - discount + tax));
    }

    internal static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    internal static OperationResult<bool> ValidatePayment(decimal paid, decimal total)
    {
        if (paid < 0 || paid > total)
            return OperationResult<bool>.ValidationFailure("Paid amount cannot be negative or exceed the invoice total.");
        return OperationResult<bool>.Success(true);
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

    internal static Dictionary<string, object?> InvoiceRecord(long id, string number, string party, DateOnly date,
        (decimal Subtotal, decimal Discount, decimal Tax, decimal Total) totals, decimal paid, string method,
        IReadOnlyList<SalesInvoiceLine> salesLines, IReadOnlyDictionary<long, Product> products,
        IReadOnlyDictionary<long, Brand> brands) => new()
        {
            ["id"] = id,
            ["invoiceNumber"] = number,
            ["customerName"] = party,
            ["supplierName"] = party,
            ["partyName"] = party,
            ["invoiceDate"] = date,
            ["subtotal"] = totals.Subtotal,
            ["discountTotal"] = totals.Discount,
            ["taxAmount"] = totals.Tax,
            ["totalAmount"] = totals.Total,
            ["paidAmount"] = paid,
            ["balanceAmount"] = totals.Total - paid,
            ["paymentStatus"] = PaymentStatus(paid, totals.Total),
            ["paymentMethod"] = method,
            ["lines"] = salesLines.Select(line =>
            {
                var product = line.ProductId is { } productId ? products.GetValueOrDefault(productId) : null;
                var brand = product?.BrandId is { } brandId ? brands.GetValueOrDefault(brandId) : null;
                return new Dictionary<string, object?>
                {
                    ["productId"] = line.ProductId,
                    ["productName"] = line.ProductNameSnapshot,
                    ["quantityUnit"] = line.QuantityUnitSnapshot,
                    ["brandId"] = product?.BrandId,
                    ["brandName"] = brand?.Name,
                    ["companyName"] = brand?.CompanyName,
                    ["quantity"] = line.Quantity,
                    ["rate"] = line.SellingPrice,
                    ["sellingPrice"] = line.SellingPrice,
                    ["discountPercentage"] = line.DiscountPercentage,
                    ["gstPercentage"] = line.GstPercentage,
                    ["taxAmount"] = line.TaxAmount
                };
            }).ToArray()
        };

    internal static string PaymentStatus(decimal paid, decimal total) => paid >= total ? "Paid" : paid > 0 ? "Partial" : "Unpaid";
    internal static async Task<string> NextNumber(IUnitOfWork unitOfWork, string documentType, string fallbackPrefix, CancellationToken token)
    {
        var profile = await unitOfWork.Repository<CompanyProfile>().Query().FirstOrDefaultAsync(item => item.IsSingleton, token);
        var configuredPrefix = profile?.InvoicePrefix;
        var prefix = string.IsNullOrWhiteSpace(configuredPrefix) ? fallbackPrefix : configuredPrefix.Trim();
        var sequence = await unitOfWork.NextInvoiceSequenceAsync(documentType, prefix, token);
        return $"{prefix}-{sequence:D6}";
    }
}

public sealed class CreatePurchaseInvoiceHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreatePurchaseInvoiceCommand, OperationResult<Dictionary<string, object?>>>
{
    public async Task<OperationResult<Dictionary<string, object?>>> Handle(
        CreatePurchaseInvoiceCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var supplier = await unitOfWork.Repository<Supplier>().FindAsync(cancellationToken, request.SupplierId)
            ;
        if (supplier is null)
            return OperationResult<Dictionary<string, object?>>.ValidationFailure("The selected supplier does not exist.");
        var productResult = await CreateSalesInvoiceHandler.LoadProducts(
            unitOfWork, request.Lines.Select(line => line.ProductId), cancellationToken);
        if (!productResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(productResult);
        var products = productResult.Value!;
        var locationResult = await CreateSalesInvoiceHandler.PrimaryLocation(unitOfWork, cancellationToken);
        if (!locationResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var totals = CreateSalesInvoiceHandler.Calculate(request.Lines.Select(line => (line.Quantity, line.PurchaseRate, line.DiscountPercentage, line.GstPercentage)));
        var paymentResult = CreateSalesInvoiceHandler.ValidatePayment(request.PaidAmount, totals.Total);
        if (!paymentResult.IsSuccess)
            return OperationResult<Dictionary<string, object?>>.FromFailure(paymentResult);

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = new PurchaseInvoice
            {
                InvoiceNumber = await CreateSalesInvoiceHandler.NextNumber(unitOfWork, "Purchase", "PUR", token),
                SupplierId = supplier.Id,
                SupplierInvoiceNumber = $"PENDING-{Guid.NewGuid():N}",
                InvoiceDate = request.InvoiceDate,
                Status = "Posted",
                Subtotal = totals.Subtotal,
                DiscountAmount = totals.Discount,
                TaxAmount = totals.Tax,
                TotalAmount = totals.Total,
                Notes = request.Notes
            };
            await unitOfWork.Repository<PurchaseInvoice>().AddAsync(invoice, token);
            await unitOfWork.SaveChangesAsync(token);
            invoice.SupplierInvoiceNumber = $"SUPINV-{invoice.Id.ToString("D2", CultureInfo.InvariantCulture)}";
            if (await unitOfWork.Repository<PurchaseInvoice>().Query().AnyAsync(
                    item => item.Id != invoice.Id && item.SupplierId == supplier.Id &&
                            item.SupplierInvoiceNumber == invoice.SupplierInvoiceNumber, token))
                return OperationResult<Dictionary<string, object?>>.ValidationFailure(
                    "The generated supplier invoice number already exists.");
            await unitOfWork.SaveChangesAsync(token);
            var lines = request.Lines.Select((line, index) =>
            {
                var product = products[line.ProductId];
                var amount = CreateSalesInvoiceHandler.Calculate([(line.Quantity, line.PurchaseRate, line.DiscountPercentage, line.GstPercentage)]);
                return new PurchaseInvoiceLine
                {
                    PurchaseInvoiceId = invoice.Id,
                    LineNumber = index + 1,
                    ProductId = product.Id,
                    ProductCodeSnapshot = product.ProductCode,
                    ProductNameSnapshot = product.ProductName,
                    HsnCodeSnapshot = product.HsnCode,
                    Quantity = line.Quantity,
                    PurchaseRate = line.PurchaseRate,
                    DiscountPercentage = line.DiscountPercentage,
                    DiscountAmount = amount.Discount,
                    GstPercentage = line.GstPercentage,
                    TaxAmount = amount.Tax,
                    LineTotal = amount.Total
                };
            }).ToArray();
            await unitOfWork.Repository<PurchaseInvoiceLine>().AddRangeAsync(lines, token);
            var stockResult = await CreateSalesInvoiceHandler.ApplyStockChanges(unitOfWork, products,
                request.Lines.Select(line => (line.ProductId, line.Quantity)), location.Id, "Purchase", invoice.Id, invoice.InvoiceNumber, token);
            if (!stockResult.IsSuccess)
                return OperationResult<Dictionary<string, object?>>.FromFailure(stockResult);
            if (request.PaidAmount > 0)
                await AddSupplierPayment(unitOfWork, supplier.Id, invoice.Id, request.PaidAmount, request.PaymentMethod, DateTimeOffset.UtcNow, token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<Dictionary<string, object?>>.Success(new Dictionary<string, object?>
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["supplierInvoiceNumber"] = invoice.SupplierInvoiceNumber,
                ["supplierName"] = supplier.Name,
                ["invoiceDate"] = invoice.InvoiceDate,
                ["subtotal"] = totals.Subtotal,
                ["taxAmount"] = totals.Tax,
                ["totalAmount"] = totals.Total,
                ["paidAmount"] = request.PaidAmount,
                ["balanceAmount"] = totals.Total - request.PaidAmount,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(request.PaidAmount, totals.Total)
            });
        }, cancellationToken);
    }

    internal static async Task AddSupplierPayment(IUnitOfWork unitOfWork, long supplierId, long invoiceId, decimal amount,
        string method, DateTimeOffset paidAt, CancellationToken token)
    {
        var payment = new SupplierPayment
        {
            PaymentNumber = $"SP-{Guid.NewGuid():N}"[..19],
            SupplierId = supplierId,
            Amount = amount,
            PaymentMethod = method,
            PaidAt = paidAt
        };
        await unitOfWork.Repository<SupplierPayment>().AddAsync(payment, token);
        await unitOfWork.SaveChangesAsync(token);
        await unitOfWork.Repository<SupplierPaymentAllocation>().AddAsync(new SupplierPaymentAllocation
        {
            SupplierPaymentId = payment.Id,
            PurchaseInvoiceId = invoiceId,
            Amount = amount
        }, token);
    }
}

public sealed class RecordCustomerPaymentHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RecordCustomerPaymentCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(RecordCustomerPaymentCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, request.SalesId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The sales invoice does not exist.");
        if (invoice.CustomerId != request.CustomerId)
            return OperationResult<bool>.ValidationFailure("The selected customer does not match the invoice.");
        var allocated = await unitOfWork.Repository<CustomerPaymentAllocation>().Query()
            .Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returned = await unitOfWork.Repository<SalesReturn>().Query()
            .Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        if (request.Amount > invoice.TotalAmount - allocated - returned)
            return OperationResult<bool>.ValidationFailure("Payment exceeds the invoice's outstanding balance.");
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await CreateSalesInvoiceHandler.AddCustomerPayment(unitOfWork, request.CustomerId, invoice.Id, request.Amount, request.Method, CreateSalesInvoiceHandler.PaymentDateAtUtcMidnight(request.PaidAt), token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}

public sealed class RecordSupplierPaymentHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<RecordSupplierPaymentCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(RecordSupplierPaymentCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var invoice = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, request.PurchaseId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The purchase invoice does not exist.");
        if (invoice.SupplierId != request.SupplierId)
            return OperationResult<bool>.ValidationFailure("The selected supplier does not match the invoice.");
        var allocated = await unitOfWork.Repository<SupplierPaymentAllocation>().Query()
            .Where(item => item.PurchaseInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returned = await unitOfWork.Repository<PurchaseReturn>().Query()
            .Where(item => item.PurchaseInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        if (request.Amount > invoice.TotalAmount - allocated - returned)
            return OperationResult<bool>.ValidationFailure("Payment exceeds the invoice's outstanding balance.");
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await CreatePurchaseInvoiceHandler.AddSupplierPayment(unitOfWork, request.SupplierId, invoice.Id, request.Amount, request.Method, CreateSalesInvoiceHandler.PaymentDateAtUtcMidnight(request.PaidAt), token);
            await unitOfWork.SaveChangesAsync(token);
            return OperationResult<bool>.Success(true);
        }, cancellationToken);
    }
}

public sealed class CreateSalesReturnHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreateSalesReturnCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(CreateSalesReturnCommand command, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, command.Request.SalesId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The sales invoice does not exist.");
        return await ReturnProcessor.ProcessSalesAsync(unitOfWork, invoice, command.Request, cancellationToken);
    }
}

public sealed class CreatePurchaseReturnHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<CreatePurchaseReturnCommand, OperationResult<bool>>
{
    public async Task<OperationResult<bool>> Handle(CreatePurchaseReturnCommand command, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, command.Request.PurchaseId)
            ;
        if (invoice is null)
            return OperationResult<bool>.ValidationFailure("The purchase invoice does not exist.");
        return await ReturnProcessor.ProcessPurchaseAsync(unitOfWork, invoice, command.Request, cancellationToken);
    }
}

internal static class ReturnProcessor
{
    public static async Task<OperationResult<bool>> ProcessSalesAsync(
        IUnitOfWork unitOfWork, SalesInvoice invoice, SalesReturnRequest request, CancellationToken token)
    {
        var original = await unitOfWork.Repository<SalesInvoiceLine>().Query().Where(item => item.SalesInvoiceId == invoice.Id).ToListAsync(token);
        var prior = await (from ret in unitOfWork.Repository<SalesReturn>().Query()
                           join line in unitOfWork.Repository<SalesReturnLine>().Query() on ret.Id equals line.SalesReturnId
                           where ret.SalesInvoiceId == invoice.Id
                           select new { line.ProductId, line.Quantity }).ToListAsync(token);
        var locationResult = await CreateSalesInvoiceHandler.PrimaryLocation(unitOfWork, token);
        if (!locationResult.IsSuccess)
            return OperationResult<bool>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var productResult = await CreateSalesInvoiceHandler.LoadProducts(
            unitOfWork, request.Lines.Select(line => line.ProductId), token);
        if (!productResult.IsSuccess)
            return OperationResult<bool>.FromFailure(productResult);
        var products = productResult.Value!;
        foreach (var line in request.Lines.GroupBy(item => item.ProductId).Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) }))
        {
            var invoicedQty = original.Where(item => item.ProductId == line.ProductId).Sum(item => item.Quantity);
            var returnedQty = prior.Where(item => item.ProductId == line.ProductId).Sum(item => item.Quantity);
            if (line.Quantity > invoicedQty - returnedQty)
                return OperationResult<bool>.ValidationFailure(
                    $"Return quantity exceeds the remaining invoiced quantity for {products[line.ProductId].ProductName}.");
        }
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var returnTotal = request.Lines.Sum(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var taxable = item.Quantity * source.SellingPrice * (1 - source.DiscountPercentage / 100m);
                return CreateSalesInvoiceHandler.Money(taxable + taxable * source.GstPercentage / 100m);
            });
            var returned = new SalesReturn { ReturnNumber = $"SR-{Guid.NewGuid():N}"[..19], SalesInvoiceId = invoice.Id, ReturnDate = DateOnly.FromDateTime(DateTime.UtcNow), TotalAmount = returnTotal };
            await unitOfWork.Repository<SalesReturn>().AddAsync(returned, ct);
            await unitOfWork.SaveChangesAsync(ct);
            var returnLines = request.Lines.Select(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var tax = CreateSalesInvoiceHandler.Money(item.Quantity * source.SellingPrice * (1 - source.DiscountPercentage / 100m) * source.GstPercentage / 100m);
                var total = CreateSalesInvoiceHandler.Money(item.Quantity * source.SellingPrice * (1 - source.DiscountPercentage / 100m) + tax);
                return new SalesReturnLine { SalesReturnId = returned.Id, SalesInvoiceLineId = source.Id, ProductId = item.ProductId, Quantity = item.Quantity, UnitRate = source.SellingPrice, TaxAmount = tax, LineTotal = total, Reason = item.Reason };
            }).ToArray();
            await unitOfWork.Repository<SalesReturnLine>().AddRangeAsync(returnLines, ct);
            var stockResult = await CreateSalesInvoiceHandler.ApplyStockChanges(
                unitOfWork, products, request.Lines.Select(item => (item.ProductId, item.Quantity)),
                location.Id, "SalesReturn", returned.Id, returned.ReturnNumber, ct);
            if (!stockResult.IsSuccess)
                return OperationResult<bool>.FromFailure(stockResult);
            await unitOfWork.SaveChangesAsync(ct);
            return OperationResult<bool>.Success(true);
        }, token);
    }

    public static async Task<OperationResult<bool>> ProcessPurchaseAsync(
        IUnitOfWork unitOfWork, PurchaseInvoice invoice, PurchaseReturnRequest request, CancellationToken token)
    {
        var original = await unitOfWork.Repository<PurchaseInvoiceLine>().Query().Where(item => item.PurchaseInvoiceId == invoice.Id).ToListAsync(token);
        var prior = await (from ret in unitOfWork.Repository<PurchaseReturn>().Query()
                           join line in unitOfWork.Repository<PurchaseReturnLine>().Query() on ret.Id equals line.PurchaseReturnId
                           where ret.PurchaseInvoiceId == invoice.Id
                           select new { line.ProductId, line.Quantity }).ToListAsync(token);
        var locationResult = await CreateSalesInvoiceHandler.PrimaryLocation(unitOfWork, token);
        if (!locationResult.IsSuccess)
            return OperationResult<bool>.FromFailure(locationResult);
        var location = locationResult.Value!;
        var productResult = await CreateSalesInvoiceHandler.LoadProducts(
            unitOfWork, request.Lines.Select(line => line.ProductId), token);
        if (!productResult.IsSuccess)
            return OperationResult<bool>.FromFailure(productResult);
        var products = productResult.Value!;
        foreach (var line in request.Lines.GroupBy(item => item.ProductId).Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) }))
        {
            var invoicedQty = original.Where(item => item.ProductId == line.ProductId).Sum(item => item.Quantity);
            var returnedQty = prior.Where(item => item.ProductId == line.ProductId).Sum(item => item.Quantity);
            if (line.Quantity > invoicedQty - returnedQty)
                return OperationResult<bool>.ValidationFailure(
                    $"Return quantity exceeds the remaining invoiced quantity for {products[line.ProductId].ProductName}.");
        }
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var returnTotal = request.Lines.Sum(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var taxable = item.Quantity * source.PurchaseRate * (1 - source.DiscountPercentage / 100m);
                return CreateSalesInvoiceHandler.Money(taxable + taxable * source.GstPercentage / 100m);
            });
            var returned = new PurchaseReturn { ReturnNumber = $"PR-{Guid.NewGuid():N}"[..19], PurchaseInvoiceId = invoice.Id, ReturnDate = DateOnly.FromDateTime(DateTime.UtcNow), TotalAmount = returnTotal };
            await unitOfWork.Repository<PurchaseReturn>().AddAsync(returned, ct);
            await unitOfWork.SaveChangesAsync(ct);
            var returnLines = request.Lines.Select(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var tax = CreateSalesInvoiceHandler.Money(item.Quantity * source.PurchaseRate * (1 - source.DiscountPercentage / 100m) * source.GstPercentage / 100m);
                var total = CreateSalesInvoiceHandler.Money(item.Quantity * source.PurchaseRate * (1 - source.DiscountPercentage / 100m) + tax);
                return new PurchaseReturnLine { PurchaseReturnId = returned.Id, PurchaseInvoiceLineId = source.Id, ProductId = item.ProductId, Quantity = item.Quantity, UnitRate = source.PurchaseRate, TaxAmount = tax, LineTotal = total, Reason = item.Reason };
            }).ToArray();
            await unitOfWork.Repository<PurchaseReturnLine>().AddRangeAsync(returnLines, ct);
            var stockResult = await CreateSalesInvoiceHandler.ApplyStockChanges(
                unitOfWork, products, request.Lines.Select(item => (item.ProductId, -item.Quantity)),
                location.Id, "PurchaseReturn", returned.Id, returned.ReturnNumber, ct);
            if (!stockResult.IsSuccess)
                return OperationResult<bool>.FromFailure(stockResult);
            await unitOfWork.SaveChangesAsync(ct);
            return OperationResult<bool>.Success(true);
        }, token);
    }
}

public sealed class InvoiceListHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<InvoiceListQuery, OperationResult<PageResult<Dictionary<string, object?>>>>
{
    public async Task<OperationResult<PageResult<Dictionary<string, object?>>>> Handle(
        InvoiceListQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Page.Search) && string.IsNullOrWhiteSpace(request.Page.SortBy))
            return OperationResult<PageResult<Dictionary<string, object?>>>.Success(request.Sales
                ? await SalesPage(unitOfWork, request.Page, cancellationToken)
                : await PurchasePage(unitOfWork, request.Page, cancellationToken));

        var records = request.Sales
            ? await SalesRecords(unitOfWork, cancellationToken)
            : await PurchaseRecords(unitOfWork, cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.Page.Search))
            records = records.Where(item => item.Values.Any(value => value?.ToString()?.Contains(request.Page.Search, StringComparison.OrdinalIgnoreCase) == true)).ToList();
        var count = records.Count;
        if (!string.IsNullOrWhiteSpace(request.Page.SortBy))
            records = string.Equals(request.Page.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? records.OrderByDescending(item => item.GetValueOrDefault(request.Page.SortBy)?.ToString(), StringComparer.OrdinalIgnoreCase).ToList()
                : records.OrderBy(item => item.GetValueOrDefault(request.Page.SortBy)?.ToString(), StringComparer.OrdinalIgnoreCase).ToList();
        var page = Math.Max(1, request.Page.Page);
        var size = Math.Clamp(request.Page.PageSize, 1, 200);
        return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
            new PageResult<Dictionary<string, object?>>(records.Skip((page - 1) * size).Take(size).ToArray(), count, page, size));
    }

    private static async Task<PageResult<Dictionary<string, object?>>> SalesPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var invoicesQuery = uow.Repository<SalesInvoice>().Query();
        var totalCount = await invoicesQuery.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var invoices = await invoicesQuery
            .OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var customerIds = invoices.Where(item => item.CustomerId.HasValue)
            .Select(item => item.CustomerId!.Value).Distinct().ToArray();
        var customers = customerIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<CustomerPaymentAllocation>().Query()
                .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
                .GroupBy(item => item.SalesInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<SalesReturn>().Query()
                .Where(item => invoiceIds.Contains(item.SalesInvoiceId))
                .GroupBy(item => item.SalesInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var items = invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["customerName"] = invoice.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, "Walk-in") : "Walk-in",
                ["invoiceDate"] = invoice.InvoiceDate,
                ["subtotal"] = invoice.Subtotal,
                ["taxAmount"] = invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paidAmount"] = paid,
                ["balanceAmount"] = invoice.TotalAmount - paid - returned,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paid + returned, invoice.TotalAmount)
            };
        }).ToArray();
        return new PageResult<Dictionary<string, object?>>(items, totalCount, pageNumber, pageSize);
    }

    private static async Task<PageResult<Dictionary<string, object?>>> PurchasePage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var invoicesQuery = uow.Repository<PurchaseInvoice>().Query();
        var totalCount = await invoicesQuery.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var invoices = await invoicesQuery
            .OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(token);
        var invoiceIds = invoices.Select(item => item.Id).ToArray();
        var supplierIds = invoices.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = supplierIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<SupplierPaymentAllocation>().Query()
                .Where(item => invoiceIds.Contains(item.PurchaseInvoiceId))
                .GroupBy(item => item.PurchaseInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = invoiceIds.Length == 0
            ? new Dictionary<long, decimal>()
            : await uow.Repository<PurchaseReturn>().Query()
                .Where(item => invoiceIds.Contains(item.PurchaseInvoiceId))
                .GroupBy(item => item.PurchaseInvoiceId)
                .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var items = invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["supplierInvoiceNumber"] = invoice.SupplierInvoiceNumber,
                ["supplierName"] = suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                ["invoiceDate"] = invoice.InvoiceDate,
                ["subtotal"] = invoice.Subtotal,
                ["taxAmount"] = invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paidAmount"] = paid,
                ["balanceAmount"] = invoice.TotalAmount - paid - returned,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paid + returned, invoice.TotalAmount)
            };
        }).ToArray();
        return new PageResult<Dictionary<string, object?>>(items, totalCount, pageNumber, pageSize);
    }

    internal static async Task<List<Dictionary<string, object?>>> SalesRecords(IUnitOfWork uow, CancellationToken token)
    {
        var invoices = await uow.Repository<SalesInvoice>().Query().OrderByDescending(item => item.InvoiceDate).ToListAsync(token);
        var customerIds = invoices.Where(item => item.CustomerId.HasValue)
            .Select(item => item.CustomerId!.Value).Distinct().ToArray();
        var customers = customerIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = await uow.Repository<CustomerPaymentAllocation>().Query()
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = await uow.Repository<SalesReturn>().Query()
            .GroupBy(item => item.SalesInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        return invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["customerName"] = invoice.CustomerId is { } id ? customers.GetValueOrDefault(id, "Walk-in") : "Walk-in",
                ["invoiceDate"] = invoice.InvoiceDate,
                ["subtotal"] = invoice.Subtotal,
                ["taxAmount"] = invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paidAmount"] = paid,
                ["balanceAmount"] = invoice.TotalAmount - paid - returned,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paid + returned, invoice.TotalAmount)
            };
        }).ToList();
    }

    internal static async Task<List<Dictionary<string, object?>>> PurchaseRecords(IUnitOfWork uow, CancellationToken token)
    {
        var invoices = await uow.Repository<PurchaseInvoice>().Query().OrderByDescending(item => item.InvoiceDate).ToListAsync(token);
        var supplierIds = invoices.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = supplierIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paidByInvoice = await uow.Repository<SupplierPaymentAllocation>().Query()
            .GroupBy(item => item.PurchaseInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        var returnedByInvoice = await uow.Repository<PurchaseReturn>().Query()
            .GroupBy(item => item.PurchaseInvoiceId)
            .Select(group => new { InvoiceId = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(item => item.InvoiceId, item => item.Amount, token);
        return invoices.Select(invoice =>
        {
            var paid = paidByInvoice.GetValueOrDefault(invoice.Id);
            var returned = returnedByInvoice.GetValueOrDefault(invoice.Id);
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["id"] = invoice.Id,
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["supplierInvoiceNumber"] = invoice.SupplierInvoiceNumber,
                ["supplierName"] = suppliers.GetValueOrDefault(invoice.SupplierId, string.Empty),
                ["invoiceDate"] = invoice.InvoiceDate,
                ["subtotal"] = invoice.Subtotal,
                ["taxAmount"] = invoice.TaxAmount,
                ["totalAmount"] = invoice.TotalAmount,
                ["paidAmount"] = paid,
                ["balanceAmount"] = invoice.TotalAmount - paid - returned,
                ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paid + returned, invoice.TotalAmount)
            };
        }).ToList();
    }
}

public sealed class InvoiceDetailHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<InvoiceDetailQuery, OperationResult<Dictionary<string, object?>?>>
{
    public async Task<OperationResult<Dictionary<string, object?>?>> Handle(
        InvoiceDetailQuery request, CancellationToken cancellationToken)
    {
        if (request.Sales)
        {
            var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, request.Id);
            if (invoice is null) return OperationResult<Dictionary<string, object?>?>.Success(null);
            var lines = await unitOfWork.Repository<SalesInvoiceLine>().Query().Where(item => item.SalesInvoiceId == invoice.Id).OrderBy(item => item.LineNumber).ToListAsync(cancellationToken);
            var productIds = lines.Where(line => line.ProductId.HasValue)
                .Select(line => line.ProductId.GetValueOrDefault()).Distinct().ToArray();
            var products = await unitOfWork.Repository<Product>().Query().Where(item => productIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
            var brands = await CreateSalesInvoiceHandler.LoadBrands(unitOfWork, products.Values.Select(product => product.BrandId), cancellationToken);
            var customer = invoice.CustomerId is { } customerId ? await unitOfWork.Repository<Customer>().FindAsync(cancellationToken, customerId) : null;
            var paid = await unitOfWork.Repository<CustomerPaymentAllocation>().Query().Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            var returned = await unitOfWork.Repository<SalesReturn>().Query().Where(item => item.SalesInvoiceId == invoice.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
            var totals = (invoice.Subtotal, invoice.DiscountAmount, invoice.TaxAmount, invoice.TotalAmount);
            var record = CreateSalesInvoiceHandler.InvoiceRecord(invoice.Id, invoice.InvoiceNumber, customer?.Name ?? "Walk-in", invoice.InvoiceDate, totals, paid + returned, "Cash", lines, products, brands);
            record["paidAmount"] = paid;
            record["balanceAmount"] = invoice.TotalAmount - paid - returned;
            record["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paid + returned, invoice.TotalAmount);
            record["customerPhone"] = customer?.Phone;
            record["notes"] = invoice.Notes;
            return OperationResult<Dictionary<string, object?>?>.Success(record);
        }
        var purchase = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, request.Id);
        if (purchase is null) return OperationResult<Dictionary<string, object?>?>.Success(null);
        var purchaseLines = await unitOfWork.Repository<PurchaseInvoiceLine>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).OrderBy(item => item.LineNumber).ToListAsync(cancellationToken);
        var purchaseProductIds = purchaseLines.Select(line => line.ProductId).Distinct().ToArray();
        var purchaseProducts = purchaseProductIds.Length == 0
            ? new Dictionary<long, Product>()
            : await unitOfWork.Repository<Product>().Query()
                .Where(item => purchaseProductIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, cancellationToken);
        var purchaseBrands = await CreateSalesInvoiceHandler.LoadBrands(
            unitOfWork, purchaseProducts.Values.Select(product => product.BrandId), cancellationToken);
        var supplier = await unitOfWork.Repository<Supplier>().FindAsync(cancellationToken, purchase.SupplierId);
        var company = await unitOfWork.Repository<CompanyProfile>().Query()
            .FirstOrDefaultAsync(item => item.IsSingleton, cancellationToken);
        var paidAmount = await unitOfWork.Repository<SupplierPaymentAllocation>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var returnedAmount = await unitOfWork.Repository<PurchaseReturn>().Query().Where(item => item.PurchaseInvoiceId == purchase.Id).SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        return OperationResult<Dictionary<string, object?>?>.Success(new Dictionary<string, object?>
        {
            ["id"] = purchase.Id,
            ["invoiceNumber"] = purchase.InvoiceNumber,
            ["supplierInvoiceNumber"] = purchase.SupplierInvoiceNumber,
            ["supplierName"] = supplier?.Name,
            ["partyName"] = supplier?.Name,
            ["supplierCode"] = supplier?.Code,
            ["supplierPhone"] = supplier?.Phone,
            ["supplierEmail"] = supplier?.Email,
            ["supplierGstin"] = supplier?.Gstin,
            ["supplierAddress"] = supplier?.Address,
            ["companyName"] = company?.BusinessName,
            ["companyLegalName"] = company?.LegalName,
            ["companyPhone"] = company?.Phone,
            ["companyEmail"] = company?.Email,
            ["companyGstin"] = company?.Gstin,
            ["companyAddress"] = company?.Address,
            ["invoiceDate"] = purchase.InvoiceDate,
            ["subtotal"] = purchase.Subtotal,
            ["discountTotal"] = purchase.DiscountAmount,
            ["taxAmount"] = purchase.TaxAmount,
            ["totalAmount"] = purchase.TotalAmount,
            ["paidAmount"] = paidAmount,
            ["balanceAmount"] = purchase.TotalAmount - paidAmount - returnedAmount,
            ["paymentStatus"] = CreateSalesInvoiceHandler.PaymentStatus(paidAmount + returnedAmount, purchase.TotalAmount),
            ["lines"] = purchaseLines.Select(line =>
            {
                var product = purchaseProducts.GetValueOrDefault(line.ProductId);
                var brand = product?.BrandId is { } brandId ? purchaseBrands.GetValueOrDefault(brandId) : null;
                return new Dictionary<string, object?>
                {
                    ["productId"] = line.ProductId,
                    ["productName"] = line.ProductNameSnapshot,
                    ["brandId"] = product?.BrandId,
                    ["brandName"] = brand?.Name,
                    ["companyName"] = brand?.CompanyName,
                    ["quantity"] = line.Quantity,
                    ["rate"] = line.PurchaseRate,
                    ["discountPercentage"] = line.DiscountPercentage,
                    ["gstPercentage"] = line.GstPercentage
                };
            }).ToArray()
        });
    }
}

public sealed class DocumentListHandler(IUnitOfWork unitOfWork)
    : IRequestHandler<DocumentListQuery, OperationResult<PageResult<Dictionary<string, object?>>>>
{
    public async Task<OperationResult<PageResult<Dictionary<string, object?>>>> Handle(
        DocumentListQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Page.Search))
            return OperationResult<PageResult<Dictionary<string, object?>>>.Success(request.Kind.ToLowerInvariant() switch
            {
                "sales-returns" => await SalesReturnsPage(unitOfWork, request.Page, cancellationToken),
                "purchase-returns" => await PurchaseReturnsPage(unitOfWork, request.Page, cancellationToken),
                "customer-payments" => await CustomerPaymentsPage(unitOfWork, request.Page, cancellationToken),
                "supplier-payments" => await SupplierPaymentsPage(unitOfWork, request.Page, cancellationToken),
                _ => new PageResult<Dictionary<string, object?>>([], 0, Math.Max(1, request.Page.Page), Math.Clamp(request.Page.PageSize, 1, 200))
            });

        var records = request.Kind.ToLowerInvariant() switch
        {
            "sales-returns" => await SalesReturns(unitOfWork, cancellationToken),
            "purchase-returns" => await PurchaseReturns(unitOfWork, cancellationToken),
            "customer-payments" => await CustomerPayments(unitOfWork, cancellationToken),
            "supplier-payments" => await SupplierPayments(unitOfWork, cancellationToken),
            _ => []
        };
        if (!string.IsNullOrWhiteSpace(request.Page.Search))
            records = records.Where(row => row.Values.Any(value => value?.ToString()?.Contains(request.Page.Search, StringComparison.OrdinalIgnoreCase) == true)).ToList();
        var total = records.Count;
        var page = Math.Max(1, request.Page.Page);
        var size = Math.Clamp(request.Page.PageSize, 1, 200);
        return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
            new PageResult<Dictionary<string, object?>>(records.Skip((page - 1) * size).Take(size).ToArray(), total, page, size));
    }

    private static async Task<PageResult<Dictionary<string, object?>>> SalesReturnsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<SalesReturn>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var invoiceIds = items.Select(item => item.SalesInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<SalesInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            return items.Select(item => new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["returnNumber"] = item.ReturnNumber,
                ["salesId"] = item.SalesInvoiceId,
                ["invoiceNumber"] = invoices.GetValueOrDefault(item.SalesInvoiceId),
                ["returnDate"] = item.ReturnDate,
                ["totalAmount"] = item.TotalAmount,
                ["reason"] = item.Reason
            }).ToArray();
        }, item => item.ReturnDate);
    }

    private static async Task<PageResult<Dictionary<string, object?>>> PurchaseReturnsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<PurchaseReturn>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var invoiceIds = items.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<PurchaseInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            return items.Select(item => new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["returnNumber"] = item.ReturnNumber,
                ["purchaseId"] = item.PurchaseInvoiceId,
                ["invoiceNumber"] = invoices.GetValueOrDefault(item.PurchaseInvoiceId),
                ["returnDate"] = item.ReturnDate,
                ["totalAmount"] = item.TotalAmount,
                ["reason"] = item.Reason
            }).ToArray();
        }, item => item.ReturnDate);
    }

    private static async Task<PageResult<Dictionary<string, object?>>> CustomerPaymentsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<CustomerPayment>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var customerIds = items.Select(item => item.CustomerId).Distinct().ToArray();
            var customers = customerIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<Customer>().Query().Where(item => customerIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var paymentIds = items.Select(item => item.Id).ToArray();
            var allocations = paymentIds.Length == 0
                ? []
                : await uow.Repository<CustomerPaymentAllocation>().Query()
                    .Where(item => paymentIds.Contains(item.CustomerPaymentId))
                    .ToListAsync(cancellationToken);
            var invoiceIds = allocations.Select(item => item.SalesInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<SalesInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            var invoicesByPayment = allocations
                .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
                .GroupBy(item => item.CustomerPaymentId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.SalesInvoiceId).Distinct().ToArray());
            var invoiceNumbersByPayment = allocations
                .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
                .GroupBy(item => item.CustomerPaymentId)
                .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.SalesInvoiceId]).Distinct()));
            return items.Select(item => new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["paymentNumber"] = item.PaymentNumber,
                ["customerName"] = customers.GetValueOrDefault(item.CustomerId),
                ["salesId"] = invoicesByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
                ["invoiceNumber"] = invoiceNumbersByPayment.GetValueOrDefault(item.Id),
                ["amount"] = item.Amount,
                ["method"] = item.PaymentMethod,
                ["paymentMethod"] = item.PaymentMethod,
                ["paidAt"] = item.PaidAt,
                ["referenceNumber"] = item.ReferenceNumber
            }).ToArray();
        }, item => item.PaidAt);
    }

    private static async Task<PageResult<Dictionary<string, object?>>> SupplierPaymentsPage(
        IUnitOfWork uow,
        PageQuery page,
        CancellationToken token)
    {
        var query = uow.Repository<SupplierPayment>().Query();
        return await PageDocuments(query, page, token, async (items, cancellationToken) =>
        {
            var supplierIds = items.Select(item => item.SupplierId).Distinct().ToArray();
            var suppliers = supplierIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<Supplier>().Query().Where(item => supplierIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
            var paymentIds = items.Select(item => item.Id).ToArray();
            var allocations = paymentIds.Length == 0
                ? []
                : await uow.Repository<SupplierPaymentAllocation>().Query()
                    .Where(item => paymentIds.Contains(item.SupplierPaymentId))
                    .ToListAsync(cancellationToken);
            var invoiceIds = allocations.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
            var invoices = invoiceIds.Length == 0
                ? new Dictionary<long, string>()
                : await uow.Repository<PurchaseInvoice>().Query().Where(item => invoiceIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, cancellationToken);
            var invoicesByPayment = allocations
                .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
                .GroupBy(item => item.SupplierPaymentId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.PurchaseInvoiceId).Distinct().ToArray());
            var invoiceNumbersByPayment = allocations
                .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
                .GroupBy(item => item.SupplierPaymentId)
                .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.PurchaseInvoiceId]).Distinct()));
            return items.Select(item => new Dictionary<string, object?>
            {
                ["id"] = item.Id,
                ["paymentNumber"] = item.PaymentNumber,
                ["supplierName"] = suppliers.GetValueOrDefault(item.SupplierId),
                ["purchaseId"] = invoicesByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
                ["invoiceNumber"] = invoiceNumbersByPayment.GetValueOrDefault(item.Id),
                ["amount"] = item.Amount,
                ["method"] = item.PaymentMethod,
                ["paymentMethod"] = item.PaymentMethod,
                ["paidAt"] = item.PaidAt,
                ["referenceNumber"] = item.ReferenceNumber
            }).ToArray();
        }, item => item.PaidAt);
    }

    private static async Task<PageResult<Dictionary<string, object?>>> PageDocuments<TEntity, TDate>(
        IQueryable<TEntity> query,
        PageQuery page,
        CancellationToken token,
        Func<IReadOnlyList<TEntity>, CancellationToken, Task<Dictionary<string, object?>[]>> project,
        Expression<Func<TEntity, TDate>> dateSelector)
        where TEntity : Entity
    {
        var total = await query.CountAsync(token);
        var pageNumber = Math.Max(1, page.Page);
        var pageSize = Math.Clamp(page.PageSize, 1, 200);
        var sort = query.OrderByDescending(dateSelector);
        var items = await project(
            await sort.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(token),
            token);
        return new PageResult<Dictionary<string, object?>>(items, total, pageNumber, pageSize);
    }

    private static async Task<List<Dictionary<string, object?>>> SalesReturns(IUnitOfWork uow, CancellationToken token)
    {
        var returns = await uow.Repository<SalesReturn>().Query().OrderByDescending(item => item.ReturnDate).ToListAsync(token);
        var sales = await uow.Repository<SalesInvoice>().Query().ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        return returns.Select(item => new Dictionary<string, object?> { ["id"] = item.Id, ["returnNumber"] = item.ReturnNumber, ["salesId"] = item.SalesInvoiceId, ["invoiceNumber"] = sales.GetValueOrDefault(item.SalesInvoiceId), ["returnDate"] = item.ReturnDate, ["totalAmount"] = item.TotalAmount, ["reason"] = item.Reason }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> PurchaseReturns(IUnitOfWork uow, CancellationToken token)
    {
        var returns = await uow.Repository<PurchaseReturn>().Query().OrderByDescending(item => item.ReturnDate).ToListAsync(token);
        var purchases = await uow.Repository<PurchaseInvoice>().Query().ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        return returns.Select(item => new Dictionary<string, object?> { ["id"] = item.Id, ["returnNumber"] = item.ReturnNumber, ["purchaseId"] = item.PurchaseInvoiceId, ["invoiceNumber"] = purchases.GetValueOrDefault(item.PurchaseInvoiceId), ["returnDate"] = item.ReturnDate, ["totalAmount"] = item.TotalAmount, ["reason"] = item.Reason }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> CustomerPayments(IUnitOfWork uow, CancellationToken token)
    {
        var payments = await uow.Repository<CustomerPayment>().Query().OrderByDescending(item => item.PaidAt).ToListAsync(token);
        var customers = await uow.Repository<Customer>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paymentIds = payments.Select(item => item.Id).ToArray();
        var allocations = paymentIds.Length == 0
            ? []
            : await uow.Repository<CustomerPaymentAllocation>().Query()
                .Where(item => paymentIds.Contains(item.CustomerPaymentId))
                .ToListAsync(token);
        var invoiceIds = allocations.Select(item => item.SalesInvoiceId).Distinct().ToArray();
        var invoices = invoiceIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<SalesInvoice>().Query()
                .Where(item => invoiceIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        var invoiceNumbers = allocations
            .Where(item => invoices.ContainsKey(item.SalesInvoiceId))
            .GroupBy(item => item.CustomerPaymentId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.SalesInvoiceId]).Distinct()));
        var invoiceIdsByPayment = allocations
            .GroupBy(item => item.CustomerPaymentId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.SalesInvoiceId).Distinct().ToArray());

        return payments.Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["paymentNumber"] = item.PaymentNumber,
            ["customerName"] = customers.GetValueOrDefault(item.CustomerId),
            ["salesId"] = invoiceIdsByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
            ["invoiceNumber"] = invoiceNumbers.GetValueOrDefault(item.Id),
            ["amount"] = item.Amount,
            ["method"] = item.PaymentMethod,
            ["paymentMethod"] = item.PaymentMethod,
            ["paidAt"] = item.PaidAt,
            ["referenceNumber"] = item.ReferenceNumber
        }).ToList();
    }

    private static async Task<List<Dictionary<string, object?>>> SupplierPayments(IUnitOfWork uow, CancellationToken token)
    {
        var payments = await uow.Repository<SupplierPayment>().Query().OrderByDescending(item => item.PaidAt).ToListAsync(token);
        var suppliers = await uow.Repository<Supplier>().Query().ToDictionaryAsync(item => item.Id, item => item.Name, token);
        var paymentIds = payments.Select(item => item.Id).ToArray();
        var allocations = paymentIds.Length == 0
            ? []
            : await uow.Repository<SupplierPaymentAllocation>().Query()
                .Where(item => paymentIds.Contains(item.SupplierPaymentId))
                .ToListAsync(token);
        var invoiceIds = allocations.Select(item => item.PurchaseInvoiceId).Distinct().ToArray();
        var invoices = invoiceIds.Length == 0
            ? new Dictionary<long, string>()
            : await uow.Repository<PurchaseInvoice>().Query()
                .Where(item => invoiceIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.InvoiceNumber, token);
        var invoiceNumbers = allocations
            .Where(item => invoices.ContainsKey(item.PurchaseInvoiceId))
            .GroupBy(item => item.SupplierPaymentId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => invoices[item.PurchaseInvoiceId]).Distinct()));
        var invoiceIdsByPayment = allocations
            .GroupBy(item => item.SupplierPaymentId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.PurchaseInvoiceId).Distinct().ToArray());

        return payments.Select(item => new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["paymentNumber"] = item.PaymentNumber,
            ["supplierName"] = suppliers.GetValueOrDefault(item.SupplierId),
            ["purchaseId"] = invoiceIdsByPayment.GetValueOrDefault(item.Id)?.FirstOrDefault(),
            ["invoiceNumber"] = invoiceNumbers.GetValueOrDefault(item.Id),
            ["amount"] = item.Amount,
            ["method"] = item.PaymentMethod,
            ["paymentMethod"] = item.PaymentMethod,
            ["paidAt"] = item.PaidAt,
            ["referenceNumber"] = item.ReferenceNumber
        }).ToList();
    }
}
