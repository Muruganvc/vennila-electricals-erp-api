namespace ERP.Application;

public static class DependencyInjection
{
    /// <summary>Registers application-layer handlers, validators, and request behaviors.</summary>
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
        return services;
    }

    private static void AddRecordHandlers<TEntity>(IServiceCollection services)
        where TEntity : Entity, new()
    {
        services.AddTransient<IRequestHandler<ListRecordsQuery<TEntity>, OperationResult<PageResult<RecordDto>>>, ListRecordsHandler<TEntity>>();
        services.AddTransient<IRequestHandler<GetRecordQuery<TEntity>, OperationResult<RecordDto?>>, GetRecordHandler<TEntity>>();
        services.AddTransient<IRequestHandler<SaveRecordCommand<TEntity>, OperationResult<RecordDto?>>, SaveRecordHandler<TEntity>>();
        services.AddTransient<IRequestHandler<DeleteRecordCommand<TEntity>, OperationResult<bool>>, DeleteRecordHandler<TEntity>>();
    }
}
