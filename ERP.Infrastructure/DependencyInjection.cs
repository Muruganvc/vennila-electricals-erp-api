using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Auditing;
using ERP.Infrastructure.Auditing;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("PostgreSQLConnection")
            ?? configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            connectionString = GetNpgsqlConnectionString(configuration["DATABASE_URL"]);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Configure 'ConnectionStrings:PostgreSQLConnection' or provide Render's PostgreSQL 'DATABASE_URL'.");

        services.AddDbContext<InventraDbContext>(options => options.UseNpgsql(connectionString));
        services.TryAddScoped<ICurrentUserService, NullCurrentUserService>();
        services.AddScoped<DbContext>(provider => provider.GetRequiredService<InventraDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        return services;
    }

    private static string? GetNpgsqlConnectionString(string? databaseUrl)
    {
        if (string.IsNullOrWhiteSpace(databaseUrl))
            return null;
        if (!Uri.TryCreate(databaseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
            throw new InvalidOperationException("DATABASE_URL must be a valid postgres:// or postgresql:// URI.");

        var userInfoSeparator = uri.UserInfo.IndexOf(':');
        var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (userInfoSeparator < 1 || string.IsNullOrWhiteSpace(database))
            throw new InvalidOperationException("DATABASE_URL must include a database name and username/password.");

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = database,
            Username = Uri.UnescapeDataString(uri.UserInfo[..userInfoSeparator]),
            Password = Uri.UnescapeDataString(uri.UserInfo[(userInfoSeparator + 1)..])
        };

        foreach (var parameter in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = parameter.Split('=', 2);
            if (parts.Length == 2 && Uri.UnescapeDataString(parts[0]).Equals("sslmode", StringComparison.OrdinalIgnoreCase))
            {
                var mode = Uri.UnescapeDataString(parts[1]).Replace("-", string.Empty, StringComparison.Ordinal);
                if (!Enum.TryParse<SslMode>(mode, true, out var sslMode))
                    throw new InvalidOperationException("DATABASE_URL contains an unsupported sslmode value.");
                builder.SslMode = sslMode;
            }
        }

        return builder.ConnectionString;
    }
}