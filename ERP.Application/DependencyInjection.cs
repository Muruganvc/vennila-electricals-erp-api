using ERP.Application.Behaviors;
using ERP.Application.Features.Records;
using ERP.Application.Features.Workforce;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(assembly));
        AddRecordHandlers<Category>(services);
        AddRecordHandlers<Subcategory>(services);
        AddRecordHandlers<Brand>(services);
        AddRecordHandlers<ERP.Domain.Entities.Unit>(services);
        AddRecordHandlers<Supplier>(services);
        AddRecordHandlers<Customer>(services);
        AddRecordHandlers<Employee>(services);
        AddRecordHandlers<LeaveType>(services);
        AddRecordHandlers<TaxRate>(services);
        AddRecordHandlers<Product>(services);
        AddRecordHandlers<StockLocation>(services);
        AddRecordHandlers<AppUser>(services);
        AddRecordHandlers<Role>(services);
        AddRecordHandlers<Permission>(services);
        AddRecordHandlers<AppSetting>(services);
        AddRecordHandlers<CompanyProfile>(services);
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IValidator<>), typeof(SaveRecordValidator<>));
        services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
        services.AddScoped<IWorkforceRequestService, WorkforceRequestService>();
        return services;
    }

    private static void AddRecordHandlers<TEntity>(IServiceCollection services)
        where TEntity : Entity, new()
    {
        services.AddTransient<IRequestHandler<ListRecordsQuery<TEntity>, OperationResult<PageResult<Dictionary<string, object?>>>>, ListRecordsHandler<TEntity>>();
        services.AddTransient<IRequestHandler<GetRecordQuery<TEntity>, OperationResult<Dictionary<string, object?>?>>, GetRecordHandler<TEntity>>();
        services.AddTransient<IRequestHandler<SaveRecordCommand<TEntity>, OperationResult<Dictionary<string, object?>?>>, SaveRecordHandler<TEntity>>();
        services.AddTransient<IRequestHandler<DeleteRecordCommand<TEntity>, OperationResult<bool>>, DeleteRecordHandler<TEntity>>();
    }
}
