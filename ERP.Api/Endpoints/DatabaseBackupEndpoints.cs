using System.Diagnostics;
using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using ERP.Application.Abstractions.Auditing;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ERP.Api.Endpoints;

public static class DatabaseBackupEndpoints
{
    private sealed record DatabaseBackupHistoryResponse(
        long Id,
        string? UserName,
        DateTimeOffset OccurredAt,
        string FileName,
        string? IpAddress,
        Guid? CorrelationId);
    private sealed record DatabaseBackupHistoryPageResponse(
        IReadOnlyList<DatabaseBackupHistoryResponse> Items,
        int TotalCount,
        int Page,
        int PageSize);

    private static readonly Regex TableDefinition = new(
        @"^\s*CREATE TABLE IF NOT EXISTS\s+(?<name>[a-z_][a-z0-9_]*)\s*\(",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private sealed record BackupColumn(string Name, string SqlType, string? IdentityGeneration, bool IsGenerated);
    private sealed record BackupTable(
        string Name,
        IReadOnlyList<BackupColumn> Columns,
        IReadOnlyList<string> PrimaryKeyColumns,
        IReadOnlySet<string> SelfReferenceColumns);

    public static IEndpointRouteBuilder MapDatabaseBackupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/administration/database-backup", Download)
            .WithName("DownloadDatabaseBackup")
            .RequireAuthorization(policy => policy.RequireRole("Super Admin"));
        endpoints.MapGet("/administration/database-backup/restore-script", DownloadRestoreScript)
            .WithName("DownloadDatabaseRestoreScript")
            .RequireAuthorization(policy => policy.RequireRole("Super Admin"));
        endpoints.MapGet("/administration/database-backup/history", GetDatabaseBackupHistory)
            .WithName("GetDatabaseBackupHistory")
            .RequireAuthorization(policy => policy.RequireRole("Super Admin"));
        return endpoints;
    }

    private static async Task<IResult> GetDatabaseBackupHistory(
        HttpRequest request,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, int.TryParse(request.Query["page"], out var requestedPage) ? requestedPage : 1);
        var pageSize = Math.Clamp(int.TryParse(request.Query["pageSize"], out var requestedSize) ? requestedSize : 25, 1, 100);
        var query = unitOfWork.Repository<DatabaseBackupHistory>().Query();
        var totalCount = await query.CountAsync(cancellationToken);
        var entries = await query
            .OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var userIds = entries.Where(item => item.UserId.HasValue).Select(item => item.UserId!.Value).Distinct().ToArray();
        var users = userIds.Length == 0
            ? new Dictionary<long, string>()
            : await unitOfWork.Repository<AppUser>().Query()
                .Where(user => userIds.Contains(user.Id))
                .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);
        var items = entries.Select(item => new DatabaseBackupHistoryResponse(
            item.Id,
            item.UserId is long userId ? users.GetValueOrDefault(userId) : null,
            item.OccurredAt,
            item.FileName,
            item.IpAddress,
            item.CorrelationId)).ToArray();
        return Results.Ok(new DatabaseBackupHistoryPageResponse(items, totalCount, page, pageSize));
    }

    private static async Task<IResult> Download(
        HttpContext context,
        InventraDbContext database,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("ERP.Api.DatabaseBackup");
        var connection = new NpgsqlConnectionStringBuilder(database.Database.GetDbConnection().ConnectionString);
        if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database))
            throw new InvalidOperationException("The PostgreSQL connection must include a host and database name.");

        var filePath = Path.Combine(Path.GetTempPath(), $"inventra-backup-{Guid.NewGuid():N}.sql");
        var keepFileUntilResponseCompletes = false;
        using var process = new Process { StartInfo = CreateStartInfo(connection, filePath) };
        var processStarted = false;

        try
        {
            processStarted = process.Start();
            if (!processStarted)
                throw new InvalidOperationException("Could not start pg_dump.");

            var errorOutput = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var error = await errorOutput;
            if (process.ExitCode != 0)
            {
                logger.LogError("pg_dump exited with code {ExitCode}: {Error}", process.ExitCode, error);
                return Results.Problem("Database backup failed. Check the API logs for details.", statusCode: StatusCodes.Status500InternalServerError);
            }

            if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
            {
                logger.LogError("pg_dump completed without creating a backup file.");
                return Results.Problem("Database backup failed. Check the API logs for details.", statusCode: StatusCodes.Status500InternalServerError);
            }

            context.Response.OnCompleted(() =>
            {
                File.Delete(filePath);
                return Task.CompletedTask;
            });
            keepFileUntilResponseCompletes = true;
            var fileName = $"inventra-erp-backup-{DateTime.UtcNow:yyyyMMdd-HHmmss}.sql";
            await RecordBackupHistoryAsync(unitOfWork, currentUser, fileName, cancellationToken);
            return Results.File(filePath, "application/sql", fileName);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (processStarted && !process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }
        finally
        {
            if (processStarted && !process.HasExited)
                process.Kill(entireProcessTree: true);
            if (!keepFileUntilResponseCompletes && File.Exists(filePath))
                File.Delete(filePath);
        }
    }

    private static async Task RecordBackupHistoryAsync(
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        string fileName,
        CancellationToken cancellationToken)
    {
        await unitOfWork.Repository<DatabaseBackupHistory>().AddAsync(new DatabaseBackupHistory
        {
            UserId = currentUser.UserId,
            OccurredAt = DateTimeOffset.UtcNow,
            FileName = fileName,
            CorrelationId = currentUser.CorrelationId,
            IpAddress = currentUser.IpAddress,
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static async Task<IResult> DownloadRestoreScript(
        HttpContext context,
        InventraDbContext database,
        IWebHostEnvironment environment,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("ERP.Api.DatabaseRestoreScript");
        var connection = new NpgsqlConnectionStringBuilder(database.Database.GetDbConnection().ConnectionString);
        if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database))
            throw new InvalidOperationException("The PostgreSQL connection must include a host and database name.");

        var schemaPath = Path.Combine(environment.ContentRootPath, "Database", "postgresql", "fresh-install.sql");
        if (!File.Exists(schemaPath))
            throw new FileNotFoundException("The bundled PostgreSQL fresh-install script is missing.", schemaPath);

        var schema = await File.ReadAllTextAsync(schemaPath, cancellationToken);
        var tables = TableDefinition.Matches(schema)
            .Select(match => match.Groups["name"].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (tables.Length == 0)
            throw new InvalidOperationException("The bundled PostgreSQL fresh-install script does not define any tables.");

        var filePath = Path.Combine(Path.GetTempPath(), $"inventra-restore-script-{Guid.NewGuid():N}.sql");
        var keepFileUntilResponseCompletes = false;
        try
        {
            await using var sourceDatabase = new NpgsqlConnection(connection.ConnectionString);
            await sourceDatabase.OpenAsync(cancellationToken);
            await using var snapshot = await sourceDatabase.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

            var sessionSettings = new[]
            {
                "SET LOCAL DateStyle = 'ISO, YMD';",
                "SET LOCAL TimeZone = 'UTC';",
                "SET LOCAL IntervalStyle = 'iso_8601';",
                "SET LOCAL standard_conforming_strings = on;"
            };
            foreach (var setting in sessionSettings)
            {
                await using var settings = new NpgsqlCommand(setting, sourceDatabase, snapshot);
                await settings.ExecuteNonQueryAsync(cancellationToken);
            }

            var liveTables = await ReadPublicTablesAsync(sourceDatabase, snapshot, cancellationToken);
            if (liveTables.Length == 0)
                throw new InvalidOperationException("The PostgreSQL database has no public application tables to back up.");
            var missingSchemaTables = liveTables
                .Where(table => table.Equals("database_backup_history", StringComparison.OrdinalIgnoreCase)
                    && !tables.Contains(table, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            if (missingSchemaTables.Length > 0)
                throw new InvalidOperationException(
                    $"The bundled fresh-install schema is missing database table(s): {string.Join(", ", missingSchemaTables)}.");
            var unsupportedTables = liveTables.Except(tables, StringComparer.OrdinalIgnoreCase).ToArray();
            if (unsupportedTables.Length > 0)
                throw new InvalidOperationException(
                    $"The bundled fresh-install schema is missing database table(s): {string.Join(", ", unsupportedTables)}.");
            var dataTables = tables.Where(table => liveTables.Contains(table, StringComparer.OrdinalIgnoreCase)).ToArray();
            var tableDefinitions = new List<BackupTable>(dataTables.Length);
            foreach (var table in dataTables)
                tableDefinitions.Add(await ReadTableDefinitionAsync(sourceDatabase, snapshot, table, cancellationToken));

            await using (var output = new StreamWriter(
                new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 81920, useAsync: true),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                await output.WriteAsync(schema);
                await output.WriteLineAsync();
                await output.WriteLineAsync("BEGIN;");
                await output.WriteLineAsync($"TRUNCATE TABLE {string.Join(", ", tables.Select(table => $"public.{QuoteIdentifier(table)}"))} RESTART IDENTITY CASCADE;");
                await output.WriteLineAsync("COMMIT;");
                await output.WriteLineAsync("BEGIN;");
                await output.WriteLineAsync("SET LOCAL DateStyle = 'ISO, YMD';");
                await output.WriteLineAsync("SET LOCAL TimeZone = 'UTC';");
                await output.WriteLineAsync("SET LOCAL IntervalStyle = 'iso_8601';");
                await output.WriteLineAsync("SET LOCAL standard_conforming_strings = on;");

                foreach (var table in tableDefinitions)
                    await WriteTableInsertsAsync(sourceDatabase, snapshot, output, table, cancellationToken);
                foreach (var table in tableDefinitions)
                    await WriteSelfReferenceUpdatesAsync(sourceDatabase, snapshot, output, table, cancellationToken);
                foreach (var table in tableDefinitions)
                    await WriteIdentitySequenceSqlAsync(output, table);

                await output.WriteLineAsync("COMMIT;");
                await output.FlushAsync(cancellationToken);
            }

            if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
            {
                logger.LogError("Restore script generation completed without creating a script file.");
                return Results.Problem("Restore script generation failed. Check the API logs for details.", statusCode: StatusCodes.Status500InternalServerError);
            }

            context.Response.OnCompleted(() =>
            {
                File.Delete(filePath);
                return Task.CompletedTask;
            });
            keepFileUntilResponseCompletes = true;
            var fileName = $"inventra-erp-restore-script-{DateTime.UtcNow:yyyyMMdd-HHmmss}.sql";
            await RecordBackupHistoryAsync(unitOfWork, currentUser, fileName, cancellationToken);
            return Results.File(filePath, "application/sql", fileName);
        }
        finally
        {
            if (!keepFileUntilResponseCompletes && File.Exists(filePath))
                File.Delete(filePath);
        }
    }

    private static async Task<string[]> ReadPublicTablesAsync(
        NpgsqlConnection database,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE';",
            database,
            transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var tables = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
            tables.Add(reader.GetString(0));
        return tables.ToArray();
    }

    private static async Task<BackupTable> ReadTableDefinitionAsync(
        NpgsqlConnection database,
        NpgsqlTransaction transaction,
        string tableName,
        CancellationToken cancellationToken)
    {
        const string columnsQuery = """
            SELECT info.column_name, info.is_generated, info.identity_generation,
                   pg_catalog.format_type(attribute.atttypid, attribute.atttypmod)
            FROM information_schema.columns AS info
            JOIN pg_catalog.pg_namespace AS namespace ON namespace.nspname = info.table_schema
            JOIN pg_catalog.pg_class AS relation ON relation.relnamespace = namespace.oid AND relation.relname = info.table_name
            JOIN pg_catalog.pg_attribute AS attribute ON attribute.attrelid = relation.oid
                AND attribute.attname = info.column_name AND attribute.attnum > 0 AND NOT attribute.attisdropped
            WHERE info.table_schema = 'public' AND info.table_name = @tableName
            ORDER BY info.ordinal_position;
            """;
        var columns = new List<BackupColumn>();
        await using (var command = new NpgsqlCommand(columnsQuery, database, transaction))
        {
            command.Parameters.AddWithValue("tableName", tableName);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                columns.Add(new BackupColumn(
                    reader.GetString(0),
                    reader.GetString(3),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    !string.Equals(reader.GetString(1), "NEVER", StringComparison.OrdinalIgnoreCase)));
        }

        const string primaryKeyQuery = """
            SELECT usage.column_name
            FROM information_schema.table_constraints AS tc
            JOIN information_schema.key_column_usage AS usage
                ON usage.constraint_catalog = tc.constraint_catalog
                AND usage.constraint_schema = tc.constraint_schema
                AND usage.constraint_name = tc.constraint_name
                AND usage.table_schema = tc.table_schema
                AND usage.table_name = tc.table_name
            WHERE tc.table_schema = 'public'
                AND tc.table_name = @tableName
                AND tc.constraint_type = 'PRIMARY KEY'
            ORDER BY usage.ordinal_position;
            """;
        var primaryKeyColumns = await ReadColumnNamesAsync(
            database, transaction, primaryKeyQuery, tableName, cancellationToken);

        const string selfReferenceQuery = """
            SELECT DISTINCT child.column_name
            FROM information_schema.table_constraints AS tc
            JOIN information_schema.key_column_usage AS child
                ON child.constraint_catalog = tc.constraint_catalog
                AND child.constraint_schema = tc.constraint_schema
                AND child.constraint_name = tc.constraint_name
                AND child.table_schema = tc.table_schema
                AND child.table_name = tc.table_name
            JOIN information_schema.constraint_column_usage AS parent
                ON parent.constraint_catalog = tc.constraint_catalog
                AND parent.constraint_schema = tc.constraint_schema
                AND parent.constraint_name = tc.constraint_name
            WHERE tc.constraint_type = 'FOREIGN KEY'
                AND tc.table_schema = 'public'
                AND tc.table_name = @tableName
                AND parent.table_schema = 'public'
                AND parent.table_name = @tableName;
            """;
        var selfReferenceColumns = await ReadColumnNamesAsync(
            database, transaction, selfReferenceQuery, tableName, cancellationToken);
        if (selfReferenceColumns.Any(primaryKeyColumns.Contains))
            throw new InvalidOperationException($"Table '{tableName}' has a self-reference in its primary key and cannot be safely scripted.");

        return new BackupTable(
            tableName,
            columns,
            primaryKeyColumns,
            new HashSet<string>(selfReferenceColumns, StringComparer.OrdinalIgnoreCase));
    }

    private static async Task<IReadOnlyList<string>> ReadColumnNamesAsync(
        NpgsqlConnection database,
        NpgsqlTransaction transaction,
        string query,
        string tableName,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(query, database, transaction);
        command.Parameters.AddWithValue("tableName", tableName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
            columns.Add(reader.GetString(0));
        return columns;
    }

    private static async Task WriteTableInsertsAsync(
        NpgsqlConnection database,
        NpgsqlTransaction transaction,
        StreamWriter output,
        BackupTable table,
        CancellationToken cancellationToken)
    {
        var insertColumns = table.Columns
            .Where(column => !column.IsGenerated && !table.SelfReferenceColumns.Contains(column.Name))
            .ToArray();
        if (insertColumns.Length == 0)
            throw new InvalidOperationException($"Table '{table.Name}' has no insertable columns.");

        var selected = string.Join(", ", insertColumns.Select(LiteralExpression));
        var ordering = table.PrimaryKeyColumns.Count > 0
            ? $" ORDER BY {string.Join(", ", table.PrimaryKeyColumns.Select(QuoteIdentifier))}"
            : " ORDER BY ctid";
        var query = $"SELECT {selected} FROM public.{QuoteIdentifier(table.Name)}{ordering};";
        await using var command = new NpgsqlCommand(query, database, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var columnsSql = string.Join(", ", insertColumns.Select(column => QuoteIdentifier(column.Name)));
        var overrideIdentity = insertColumns.Any(column => column.IdentityGeneration == "ALWAYS")
            ? " OVERRIDING SYSTEM VALUE"
            : string.Empty;

        while (await reader.ReadAsync(cancellationToken))
        {
            var values = Enumerable.Range(0, reader.FieldCount).Select(reader.GetString);
            await output.WriteLineAsync(
                $"INSERT INTO public.{QuoteIdentifier(table.Name)} ({columnsSql}){overrideIdentity} VALUES ({string.Join(", ", values)});");
        }
    }

    private static async Task WriteSelfReferenceUpdatesAsync(
        NpgsqlConnection database,
        NpgsqlTransaction transaction,
        StreamWriter output,
        BackupTable table,
        CancellationToken cancellationToken)
    {
        if (table.SelfReferenceColumns.Count == 0)
            return;
        if (table.PrimaryKeyColumns.Count == 0)
            throw new InvalidOperationException($"Table '{table.Name}' needs a primary key to restore self-references.");

        var keyColumns = table.PrimaryKeyColumns.Select(name => table.Columns.Single(column => column.Name == name)).ToArray();
        var referenceColumns = table.Columns.Where(column => table.SelfReferenceColumns.Contains(column.Name)).ToArray();
        var selectedColumns = keyColumns.Concat(referenceColumns).ToArray();
        var selected = string.Join(", ", selectedColumns.Select(LiteralExpression));
        var anyReference = string.Join(" OR ", referenceColumns.Select(column => $"{QuoteIdentifier(column.Name)} IS NOT NULL"));
        var ordering = string.Join(", ", table.PrimaryKeyColumns.Select(QuoteIdentifier));
        var query = $"SELECT {selected} FROM public.{QuoteIdentifier(table.Name)} WHERE {anyReference} ORDER BY {ordering};";
        await using var command = new NpgsqlCommand(query, database, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var values = Enumerable.Range(0, reader.FieldCount).Select(reader.GetString).ToArray();
            var assignments = referenceColumns.Select((column, index) =>
                $"{QuoteIdentifier(column.Name)} = {values[keyColumns.Length + index]}");
            var predicates = keyColumns.Select((column, index) =>
                $"{QuoteIdentifier(column.Name)} = {values[index]}");
            await output.WriteLineAsync(
                $"UPDATE public.{QuoteIdentifier(table.Name)} SET {string.Join(", ", assignments)} WHERE {string.Join(" AND ", predicates)};");
        }
    }

    private static async Task WriteIdentitySequenceSqlAsync(StreamWriter output, BackupTable table)
    {
        foreach (var column in table.Columns.Where(item => item.IdentityGeneration is not null))
        {
            var tableName = QuoteSqlLiteral($"public.{table.Name}");
            var columnName = QuoteSqlLiteral(column.Name);
            await output.WriteLineAsync(
                $"SELECT pg_catalog.setval(pg_catalog.pg_get_serial_sequence({tableName}, {columnName}), " +
                $"COALESCE(MAX({QuoteIdentifier(column.Name)}), 1), COUNT(*) > 0) FROM public.{QuoteIdentifier(table.Name)};");
        }
    }

    private static string LiteralExpression(BackupColumn column)
    {
        var identifier = QuoteIdentifier(column.Name);
        return $"CASE WHEN {identifier} IS NULL THEN 'NULL' " +
            $"ELSE pg_catalog.quote_literal({identifier}::text) || '::{column.SqlType}' END";
    }

    private static string QuoteIdentifier(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    private static string QuoteSqlLiteral(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static ProcessStartInfo CreateStartInfo(NpgsqlConnectionStringBuilder connection, string filePath)
    {
        var startInfo = CreateBaseStartInfo(connection);
        startInfo.ArgumentList.Add("--format=plain");
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-privileges");
        startInfo.ArgumentList.Add("--no-password");
        startInfo.ArgumentList.Add("--file");
        startInfo.ArgumentList.Add(filePath);

        return startInfo;
    }

    private static ProcessStartInfo CreateBaseStartInfo(NpgsqlConnectionStringBuilder connection)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "pg_dump",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        startInfo.Environment["PGHOST"] = connection.Host;
        startInfo.Environment["PGPORT"] = connection.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        startInfo.Environment["PGDATABASE"] = connection.Database;
        startInfo.Environment["PGUSER"] = connection.Username;
        var sslMode = connection.SslMode.ToString();
        startInfo.Environment["PGSSLMODE"] = sslMode switch
        {
            "VerifyCA" => "verify-ca",
            "VerifyFull" => "verify-full",
            var mode => mode.ToLowerInvariant()
        };
        if (sslMode is "VerifyCA" or "VerifyFull")
        {
            var rootCertificate = connection.TryGetValue("Root Certificate", out var configuredRootCertificate)
                ? configuredRootCertificate?.ToString()
                : null;
            startInfo.Environment["PGSSLROOTCERT"] = string.IsNullOrWhiteSpace(rootCertificate)
                ? "/etc/ssl/certs/ca-certificates.crt"
                : rootCertificate;
        }
        if (!string.IsNullOrEmpty(connection.Password))
            startInfo.Environment["PGPASSWORD"] = connection.Password;
        if (connection.TryGetValue("Channel Binding", out var channelBinding) && channelBinding is not null)
            startInfo.Environment["PGCHANNELBINDING"] = channelBinding.ToString()?.ToLowerInvariant();
        return startInfo;
    }
}
