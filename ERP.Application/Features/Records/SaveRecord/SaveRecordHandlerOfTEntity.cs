namespace ERP.Application.Features.Records;

public sealed class SaveRecordHandler<TEntity>(IUnitOfWork unitOfWork, IPasswordHasher<AppUser> passwordHasher)
    : IRequestHandler<SaveRecordCommand<TEntity>, OperationResult<RecordDto?>>
    where TEntity : Entity, new()
{
    /// <summary>Creates or updates an entity from the supplied record fields.</summary>
    public async Task<OperationResult<RecordDto?>> Handle(
        SaveRecordCommand<TEntity> request,
        CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<TEntity>();
        var entity = request.Id is null
            ? new TEntity()
            : await repository.FindAsync(cancellationToken, request.Id.Value);
        if (entity is null)
            return OperationResult<RecordDto?>.Success(null);

        if (request.Id is not null && entity is Product existingProduct &&
            TryReadOpeningStock(request.Body, out var requestedOpeningStock) &&
            requestedOpeningStock != existingProduct.OpeningStock)
        {
            return OperationResult<RecordDto?>.ValidationFailure(
                "Opening stock can only be set when creating a product. Use an inventory adjustment to change on-hand stock.");
        }

        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            entity = new RecordEntityBuilder<TEntity>(entity).WithValues(request.Body, request.Id is not null).Build();
            if (entity is Product candidateProduct && candidateProduct.BrandId is { } brandId &&
                !await unitOfWork.Repository<BrandCategory>().Query()
                    .AnyAsync(item => item.BrandId == brandId && item.CategoryId == candidateProduct.CategoryId, token))
                return OperationResult<RecordDto?>.ValidationFailure(
                    "The selected category is not assigned to this brand or company.");
            if (entity is Supplier supplier && request.Id is null)
                supplier.Code = $"PENDING-{Guid.NewGuid():N}";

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
                        return OperationResult<RecordDto?>.ValidationFailure(
                            "A valid email address is required to generate the initial password.");
                    temporaryPassword = $"${localPart}$";
                }
                else if (requestedPassword.Length < 12 || requestedPassword.Length > 256)
                    return OperationResult<RecordDto?>.ValidationFailure(
                        "The initial password must be between 12 and 256 characters.");
                user.PasswordHash = passwordHasher.HashPassword(user, requestedPassword ?? temporaryPassword!);
            }
            if (request.Id is null)
                await repository.AddAsync(entity, token);
            else
                repository.Update(entity);

            await unitOfWork.SaveChangesAsync(token);
            if (request.Id is null && entity is Product createdProduct)
            {
                createdProduct.ProductCode = await GenerateProductCodeAsync(token);
                await unitOfWork.SaveChangesAsync(token);
            }
            if (request.Id is null && entity is Supplier createdSupplier)
            {
                createdSupplier.Code = $"SUP-{createdSupplier.Id.ToString("D2", CultureInfo.InvariantCulture)}";
                if (await unitOfWork.Repository<Supplier>().Query()
                        .AnyAsync(item => item.Id != createdSupplier.Id && item.Code == createdSupplier.Code, token))
                    return OperationResult<RecordDto?>.ValidationFailure(
                        "The generated supplier code already exists.");
                await unitOfWork.SaveChangesAsync(token);
            }
            var relationships = await RecordRelationships.ApplyAsync(unitOfWork, entity, request.Body, token);
            if (!relationships.IsSuccess)
                return OperationResult<RecordDto?>.ValidationFailure(relationships.Errors);
            if (request.Id is null && entity is Product product && product.OpeningStock > 0)
            {
                var openingStock = await AddOpeningStockAsync(product, token);
                if (!openingStock.IsSuccess)
                    return OperationResult<RecordDto?>.ValidationFailure(openingStock.Errors);
            }

            var result = RecordMapper.ToRecord(entity);
            if (temporaryPassword is not null)
                result.SetValue("temporaryPassword", temporaryPassword);
            return OperationResult<RecordDto?>.Success(result);
        }, cancellationToken);
    }

    private async Task<string> GenerateProductCodeAsync(CancellationToken cancellationToken)
    {
        var existingCodes = await unitOfWork.Repository<Product>().Query()
            .Select(item => item.ProductCode)
            .ToListAsync(cancellationToken);

        var highestSequence = 0;
        var usedSequences = new HashSet<int>();
        foreach (var code in existingCodes)
        {
            if (code?.StartsWith("PROD-", StringComparison.OrdinalIgnoreCase) != true ||
                code.Length != 10 ||
                !int.TryParse(code.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
                continue;
            usedSequences.Add(sequence);
            highestSequence = Math.Max(highestSequence, sequence);
        }

        var nextSequence = highestSequence + 1;
        while (usedSequences.Contains(nextSequence))
            nextSequence++;
        return $"PROD-{nextSequence.ToString("D5", CultureInfo.InvariantCulture)}";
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
