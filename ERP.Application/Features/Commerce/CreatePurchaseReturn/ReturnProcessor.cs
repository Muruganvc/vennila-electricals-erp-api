namespace ERP.Application.Features.Commerce;

internal static class ReturnProcessor
{
    /// <summary>Records a sales return and restores returned quantities to stock.</summary>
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
                return InvoiceCalculations.Money(taxable + taxable * source.GstPercentage / 100m);
            });
            var returned = new SalesReturn { ReturnNumber = $"SR-{Guid.NewGuid():N}"[..19], SalesInvoiceId = invoice.Id, ReturnDate = DateOnly.FromDateTime(DateTime.UtcNow), TotalAmount = returnTotal };
            await unitOfWork.Repository<SalesReturn>().AddAsync(returned, ct);
            await unitOfWork.SaveChangesAsync(ct);
            var returnLines = request.Lines.Select(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var tax = InvoiceCalculations.Money(item.Quantity * source.SellingPrice * (1 - source.DiscountPercentage / 100m) * source.GstPercentage / 100m);
                var total = InvoiceCalculations.Money(item.Quantity * source.SellingPrice * (1 - source.DiscountPercentage / 100m) + tax);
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

    /// <summary>Records a purchase return and removes returned quantities from stock.</summary>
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
                return InvoiceCalculations.Money(taxable + taxable * source.GstPercentage / 100m);
            });
            var returned = new PurchaseReturn { ReturnNumber = $"PR-{Guid.NewGuid():N}"[..19], PurchaseInvoiceId = invoice.Id, ReturnDate = DateOnly.FromDateTime(DateTime.UtcNow), TotalAmount = returnTotal };
            await unitOfWork.Repository<PurchaseReturn>().AddAsync(returned, ct);
            await unitOfWork.SaveChangesAsync(ct);
            var returnLines = request.Lines.Select(item =>
            {
                var source = original.First(line => line.ProductId == item.ProductId);
                var tax = InvoiceCalculations.Money(item.Quantity * source.PurchaseRate * (1 - source.DiscountPercentage / 100m) * source.GstPercentage / 100m);
                var total = InvoiceCalculations.Money(item.Quantity * source.PurchaseRate * (1 - source.DiscountPercentage / 100m) + tax);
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
