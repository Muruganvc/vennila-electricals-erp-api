using ERP.Application.Features.Commerce;
using ERP.Application.Features.Records;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Api.Endpoints;

public static class CommerceEndpoints
{
    public static IEndpointRouteBuilder MapCommerceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapInvoiceResource(endpoints, "/sales", isSales: true);
        MapInvoiceResource(endpoints, "/purchases", isSales: false);
        MapDocumentResource(endpoints, "/sales-returns", "sales-returns");
        MapDocumentResource(endpoints, "/purchase-returns", "purchase-returns");
        MapDocumentResource(endpoints, "/customer-payments", "customer-payments");
        MapDocumentResource(endpoints, "/supplier-payments", "supplier-payments");

        endpoints.MapPost("/sales-returns", async (SalesReturnRequest request, ISender sender, CancellationToken token) =>
            await SendCommand(new CreateSalesReturnCommand(request), sender, token))
            .RequireAuthorization("permission:sales.return");
        endpoints.MapPost("/purchase-returns", async (PurchaseReturnRequest request, ISender sender, CancellationToken token) =>
            await SendCommand(new CreatePurchaseReturnCommand(request), sender, token))
            .RequireAuthorization("permission:purchases.return");
        endpoints.MapPost("/customer-payments", async (CustomerPaymentRequest request, ISender sender, CancellationToken token) =>
            await SendCommand(new RecordCustomerPaymentCommand(request), sender, token))
            .RequireAuthorization("permission:customer-payments.create");
        endpoints.MapPost("/supplier-payments", async (SupplierPaymentRequest request, ISender sender, CancellationToken token) =>
            await SendCommand(new RecordSupplierPaymentCommand(request), sender, token))
            .RequireAuthorization("permission:supplier-payments.create");
        endpoints.MapGet("/customer-payments/invoices/{invoiceId:long}/history", GetCustomerPaymentHistory)
            .RequireAuthorization("permission:customer-payments.create");
        endpoints.MapGet("/supplier-payments/invoices/{invoiceId:long}/history", GetSupplierPaymentHistory)
            .RequireAuthorization("permission:supplier-payments.create");
        return endpoints;
    }

    private static async Task<IResult> GetCustomerPaymentHistory(long invoiceId, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<SalesInvoice>().FindAsync(cancellationToken, invoiceId);
        if (invoice is null) return Results.NotFound();

        var allocations = await (
            from allocation in unitOfWork.Repository<CustomerPaymentAllocation>().Query()
            join payment in unitOfWork.Repository<CustomerPayment>().Query()
                on allocation.CustomerPaymentId equals payment.Id
            where allocation.SalesInvoiceId == invoiceId
            orderby payment.PaidAt, payment.Id
            select new
            {
                payment.PaymentNumber,
                payment.PaidAt,
                payment.PaymentMethod,
                allocation.Amount
            }).ToListAsync(cancellationToken);
        var returnedAmount = await unitOfWork.Repository<SalesReturn>().Query()
            .Where(item => item.SalesInvoiceId == invoiceId)
            .SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        var paidAmount = 0m;
        var payments = allocations.Select(item =>
        {
            paidAmount += item.Amount;
            return new
            {
                item.PaymentNumber,
                item.PaidAt,
                item.PaymentMethod,
                item.Amount,
                BalanceAfterPayment = Math.Max(0m, invoice.TotalAmount - paidAmount - returnedAmount)
            };
        }).ToArray();

        return Results.Ok(new
        {
            invoice.InvoiceNumber,
            BillAmount = invoice.TotalAmount,
            PendingAmount = Math.Max(0m, invoice.TotalAmount - paidAmount - returnedAmount),
            Payments = payments
        });
    }

    private static async Task<IResult> GetSupplierPaymentHistory(long invoiceId, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var invoice = await unitOfWork.Repository<PurchaseInvoice>().FindAsync(cancellationToken, invoiceId);
        if (invoice is null) return Results.NotFound();

        var allocations = await (
            from allocation in unitOfWork.Repository<SupplierPaymentAllocation>().Query()
            join payment in unitOfWork.Repository<SupplierPayment>().Query()
                on allocation.SupplierPaymentId equals payment.Id
            where allocation.PurchaseInvoiceId == invoiceId
            orderby payment.PaidAt, payment.Id
            select new
            {
                payment.PaymentNumber,
                payment.PaidAt,
                payment.PaymentMethod,
                allocation.Amount
            }).ToListAsync(cancellationToken);
        var returnedAmount = await unitOfWork.Repository<PurchaseReturn>().Query()
            .Where(item => item.PurchaseInvoiceId == invoiceId)
            .SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0m;
        var paidAmount = 0m;
        var payments = allocations.Select(item =>
        {
            paidAmount += item.Amount;
            return new
            {
                item.PaymentNumber,
                item.PaidAt,
                item.PaymentMethod,
                item.Amount,
                BalanceAfterPayment = Math.Max(0m, invoice.TotalAmount - paidAmount - returnedAmount)
            };
        }).ToArray();

        return Results.Ok(new
        {
            invoice.InvoiceNumber,
            BillAmount = invoice.TotalAmount,
            PendingAmount = Math.Max(0m, invoice.TotalAmount - paidAmount - returnedAmount),
            Payments = payments
        });
    }

    private static void MapInvoiceResource(IEndpointRouteBuilder endpoints, string route, bool isSales)
    {
        endpoints.MapGet(route, async (HttpRequest request, ISender sender, CancellationToken token) =>
        {
            var result = await sender.Send(new InvoiceListQuery(ReadPageQuery(request), isSales), token);
            return Results.Ok(result);
        }).RequireAuthorization($"permission:{(isSales ? "sales" : "purchases")}.read");
        endpoints.MapGet($"{route}/{{id:long}}", async (long id, ISender sender, CancellationToken token) =>
        {
            var result = await sender.Send(new InvoiceDetailQuery(id, isSales), token);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization($"permission:{(isSales ? "sales" : "purchases")}.read");
        if (isSales)
            endpoints.MapPost(route, async (CreateSalesInvoiceRequest request, ISender sender, CancellationToken token) =>
            {
                try { return Results.Created($"{route}", await sender.Send(new CreateSalesInvoiceCommand(request), token)); }
                catch (ValidationException exception) { return ValidationProblem(exception); }
            }).RequireAuthorization("permission:sales.create");
        else
            endpoints.MapPost(route, async (CreatePurchaseInvoiceRequest request, ISender sender, CancellationToken token) =>
            {
                try { return Results.Created($"{route}", await sender.Send(new CreatePurchaseInvoiceCommand(request), token)); }
                catch (ValidationException exception) { return ValidationProblem(exception); }
            }).RequireAuthorization("permission:purchases.create");
    }

    private static void MapDocumentResource(IEndpointRouteBuilder endpoints, string route, string kind)
    {
        endpoints.MapGet(route, async (HttpRequest request, ISender sender, CancellationToken token) =>
        {
            var result = await sender.Send(new DocumentListQuery(ReadPageQuery(request), kind), token);
            return Results.Ok(result);
        }).RequireAuthorization($"permission:{kind switch { "sales-returns" => "sales", "purchase-returns" => "purchases", "customer-payments" => "customer-payments", _ => "supplier-payments" }}.read");
    }

    private static async Task<IResult> SendCommand<TCommand>(TCommand command, ISender sender, CancellationToken token)
        where TCommand : notnull
    {
        try
        {
            await sender.Send(command, token);
            return Results.NoContent();
        }
        catch (ValidationException exception) { return ValidationProblem(exception); }
    }

    private static PageQuery ReadPageQuery(HttpRequest request)
    {
        var filters = request.Query
            .Where(item => item.Key.StartsWith("filter[", StringComparison.OrdinalIgnoreCase) && item.Key.EndsWith(']'))
            .ToDictionary(item => item.Key[7..^1], item => item.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        return new PageQuery(ParseInt(request.Query["page"], 1), ParseInt(request.Query["pageSize"], 10),
            request.Query["search"], request.Query["sortBy"], request.Query["sortDirection"], filters);
    }

    private static IResult ValidationProblem(ValidationException exception) => ValidationProblemResults.ToProblem(exception);

    private static int ParseInt(string? value, int fallback) => int.TryParse(value, out var parsed) ? parsed : fallback;
}
