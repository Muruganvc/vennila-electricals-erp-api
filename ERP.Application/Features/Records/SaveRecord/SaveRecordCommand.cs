using System.Globalization;
using System.Text.Json;
using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Records;

public sealed record SaveRecordCommand<TEntity>(long? Id, JsonElement Body)
    : IRequest<OperationResult<Dictionary<string, object?>?>>
    where TEntity : Entity, new();

public sealed class SaveRecordHandler<TEntity>(IUnitOfWork unitOfWork, IPasswordHasher<AppUser> passwordHasher)
    : IRequestHandler<SaveRecordCommand<TEntity>, OperationResult<Dictionary<string, object?>?>>
    where TEntity : Entity, new()
{
    public async Task<OperationResult<Dictionary<string, object?>?>> Handle(
        SaveRecordCommand<TEntity> request,
        CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<TEntity>();
        var entity = request.Id is null
            ? new TEntity()
            : await repository.FindAsync(cancellationToken, request.Id.Value);
        if (entity is null)
            return OperationResult<Dictionary<string, object?>?>.Success(null);

        if (request.Id is not null && entity is Product existingProduct &&
            TryReadOpeningStock(request.Body, out var requestedOpeningStock) &&
            requestedOpeningStock != existingProduct.OpeningStock)
        {
            return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                "Opening stock can only be set when creating a product. Use an inventory adjustment to change on-hand stock.");
        }

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            entity = new RecordEntityBuilder<TEntity>(entity).WithValues(request.Body, request.Id is not null).Build();
            if (entity is Product candidateProduct && candidateProduct.BrandId is { } brandId &&
                !await unitOfWork.Repository<BrandCategory>().Query()
                    .AnyAsync(item => item.BrandId == brandId && item.CategoryId == candidateProduct.CategoryId, token))
                return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                    "The selected category is not assigned to this brand or company.");
            if (entity is Employee employee)
            {
                if (request.Id is null)
                    employee.EmployeeCode = $"PENDING-{Guid.NewGuid():N}";
                if (await unitOfWork.Repository<Employee>().Query()
                        .AnyAsync(item => item.Id != employee.Id && item.EmployeeCode == employee.EmployeeCode, token))
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure("Employee code must be unique.");
                if (employee.UserId is { } userId && await unitOfWork.Repository<Employee>().Query()
                        .AnyAsync(item => item.Id != employee.Id && item.UserId == userId, token))
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                        "A login account can be linked to only one employee.");
            }
            if (entity is Supplier supplier && request.Id is null)
                supplier.Code = $"PENDING-{Guid.NewGuid():N}";
            if (entity is LeaveType leaveType &&
                await unitOfWork.Repository<LeaveType>().Query()
                    .AnyAsync(item => item.Id != leaveType.Id && item.Code == leaveType.Code, token))
                return OperationResult<Dictionary<string, object?>?>.ValidationFailure("Leave type code must be unique.");

            string? temporaryPassword = null;
            if (entity is AppUser user && request.Id is null)
            {
                var requestedPassword = request.Body.TryGetProperty("password", out var passwordValue) && passwordValue.ValueKind == JsonValueKind.String
                    ? passwordValue.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(requestedPassword))
                {
                    var localPart = user.Email.Split('@', 2)[0].Trim();
                    if (string.IsNullOrWhiteSpace(localPart))
                        return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                            "A valid email address is required to generate the initial password.");
                    temporaryPassword = $"${localPart}$";
                }
                else if (requestedPassword.Length < 12 || requestedPassword.Length > 256)
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                        "The initial password must be between 12 and 256 characters.");
                user.PasswordHash = passwordHasher.HashPassword(user, requestedPassword ?? temporaryPassword!);
            }
            if (request.Id is null)
                await repository.AddAsync(entity, token);
            else
                repository.Update(entity);

            await unitOfWork.SaveChangesAsync(token);
            if (request.Id is null && entity is Employee createdEmployee)
            {
                createdEmployee.EmployeeCode = $"EMP-{createdEmployee.Id.ToString(CultureInfo.InvariantCulture)}";
                if (await unitOfWork.Repository<Employee>().Query()
                        .AnyAsync(item => item.Id != createdEmployee.Id && item.EmployeeCode == createdEmployee.EmployeeCode, token))
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                        "The generated employee code already exists.");
                await unitOfWork.SaveChangesAsync(token);
            }
            if (request.Id is null && entity is Supplier createdSupplier)
            {
                createdSupplier.Code = $"SUP-{createdSupplier.Id.ToString("D2", CultureInfo.InvariantCulture)}";
                if (await unitOfWork.Repository<Supplier>().Query()
                        .AnyAsync(item => item.Id != createdSupplier.Id && item.Code == createdSupplier.Code, token))
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure(
                        "The generated supplier code already exists.");
                await unitOfWork.SaveChangesAsync(token);
            }
            var relationships = await RecordRelationships.ApplyAsync(unitOfWork, entity, request.Body, token);
            if (!relationships.IsSuccess)
                return OperationResult<Dictionary<string, object?>?>.ValidationFailure(relationships.Errors);
            if (request.Id is null && entity is Product product && product.OpeningStock > 0)
            {
                var openingStock = await AddOpeningStockAsync(product, token);
                if (!openingStock.IsSuccess)
                    return OperationResult<Dictionary<string, object?>?>.ValidationFailure(openingStock.Errors);
            }

            var result = RecordMapper.ToRecord(entity);
            if (temporaryPassword is not null)
                result["temporaryPassword"] = temporaryPassword;
            return OperationResult<Dictionary<string, object?>?>.Success(result);
        }, cancellationToken);
    }

    private static bool TryReadOpeningStock(JsonElement body, out decimal value)
    {
        foreach (var property in body.EnumerateObject())
        {
            if (!property.Name.Equals("openingStock", StringComparison.OrdinalIgnoreCase))
                continue;
            if (property.Value.ValueKind == JsonValueKind.Number)
                return property.Value.TryGetDecimal(out value);
            if (property.Value.ValueKind == JsonValueKind.String)
                return decimal.TryParse(property.Value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
            value = 0;
            return false;
        }
        value = 0;
        return false;
    }

    private async Task<OperationResult<bool>> AddOpeningStockAsync(Product product, CancellationToken cancellationToken)
    {
        var location = await unitOfWork.Repository<StockLocation>().Query()
            .Where(item => item.IsActive).OrderBy(item => item.Id).FirstOrDefaultAsync(cancellationToken)
            ;
        if (location is null)
            return OperationResult<bool>.ValidationFailure("Create an active stock location before entering opening stock.");
        await unitOfWork.Repository<StockBalance>().AddAsync(new StockBalance
        {
            ProductId = product.Id,
            StockLocationId = location.Id,
            Quantity = product.OpeningStock
        }, cancellationToken);
        await unitOfWork.Repository<StockMovement>().AddAsync(new StockMovement
        {
            ProductId = product.Id,
            StockLocationId = location.Id,
            MovementType = "Opening",
            QuantityIn = product.OpeningStock,
            BalanceAfter = product.OpeningStock,
            ReferenceType = "Opening",
            ReferenceId = product.Id,
            ReferenceNumber = $"OPEN-{product.Id}"
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }
}

public sealed class SaveRecordValidator<TEntity> : AbstractValidator<SaveRecordCommand<TEntity>>
    where TEntity : Entity, new()
{
    private static readonly IReadOnlyDictionary<Type, string[]> RequiredFields = new Dictionary<Type, string[]>
    {
        [typeof(Category)] = ["code", "name"],
        [typeof(Subcategory)] = ["categoryId", "name"],
        [typeof(Brand)] = ["name"],
        [typeof(ERP.Domain.Entities.Unit)] = ["name", "abbreviation"],
        [typeof(Supplier)] = ["name"],
        [typeof(Customer)] = ["code", "name"],
        [typeof(Employee)] = ["name"],
        [typeof(LeaveType)] = ["code", "name"],
        [typeof(TaxRate)] = ["name", "hsnCode", "percentage", "effectiveFrom"],
        [typeof(Product)] = ["productCode", "productName", "categoryId", "unitId", "gstPercentage", "mrp", "purchasePrice", "sellingPrice"],
        [typeof(StockLocation)] = ["code", "name"],
        [typeof(Role)] = ["code", "name", "permissionIds"],
        [typeof(Permission)] = ["key", "name", "category"],
        [typeof(AppSetting)] = ["key", "value"],
        [typeof(AppUser)] = ["userName", "displayName", "email", "roleIds"],
        [typeof(CompanyProfile)] = ["companyName", "legalName", "phone", "invoicePrefix", "receiptPaperWidth"]
    };

    public SaveRecordValidator()
    {
        RuleFor(command => command.Body)
            .Must(body => body.ValueKind == JsonValueKind.Object)
            .WithMessage("A JSON object is required.");
        RuleFor(command => command.Body)
            .Must(ContainsRequiredFields)
            .WithMessage("One or more required fields are missing.");
        RuleFor(command => command.Body)
            .Must(HasValidValues)
            .WithMessage("One or more values are outside the allowed range or format.");
    }

    private static bool ContainsRequiredFields(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return false;
        if (!RequiredFields.TryGetValue(typeof(TEntity), out var names))
            return body.EnumerateObject().Any();
        return names.All(name => RecordBuilder.HasValue(body, name));
    }

    private static bool HasValidValues(JsonElement body)
    {
        if (typeof(TEntity) == typeof(Product))
        {
            if (!InRange(body, "gstPercentage", 0, 100) || !AtLeastZero(body, "mrp", "purchasePrice", "sellingPrice", "wholesalePrice", "openingStock", "minimumStock", "maximumStock"))
                return false;
            if (TryDecimal(body, "minimumStock", out var minimum) && TryDecimal(body, "maximumStock", out var maximum) && maximum < minimum)
                return false;
        }
        else if (typeof(TEntity) == typeof(TaxRate) && !InRange(body, "percentage", 0, 100))
            return false;
        else if (typeof(TEntity) == typeof(ERP.Domain.Entities.Unit) && TryDecimal(body, "decimalPlaces", out var places) && (places < 0 || places > 4))
            return false;
        else if (typeof(TEntity) == typeof(Role) && TryDecimal(body, "roleLevel", out var level) && (level < 1 || level > 100))
            return false;
        return true;
    }

    private static bool AtLeastZero(JsonElement body, params string[] fields) =>
        fields.All(field => !TryDecimal(body, field, out var value) || value >= 0);

    private static bool InRange(JsonElement body, string field, decimal minimum, decimal maximum) =>
        !TryDecimal(body, field, out var value) || value >= minimum && value <= maximum;

    private static bool TryDecimal(JsonElement body, string field, out decimal value)
    {
        value = 0;
        foreach (var property in body.EnumerateObject())
        {
            if (!property.Name.Equals(field, StringComparison.OrdinalIgnoreCase))
                continue;
            return property.Value.ValueKind == JsonValueKind.Number
                ? property.Value.TryGetDecimal(out value)
                : property.Value.ValueKind == JsonValueKind.String && decimal.TryParse(property.Value.GetString(), CultureInfo.InvariantCulture, out value);
        }
        return false;
    }
}
