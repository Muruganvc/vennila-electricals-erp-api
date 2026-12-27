using System.Diagnostics;
using System.Text.RegularExpressions;
using Npgsql;

Console.WriteLine("Inventra PostgreSQL script runner");
Console.Write("PostgreSQL connection string: ");
var connectionString = Console.ReadLine();
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("A PostgreSQL connection string is required.");
    return 1;
}

var connection = new NpgsqlConnectionStringBuilder(connectionString);
if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database))
{
    Console.Error.WriteLine("The connection string must include a host and database name.");
    return 1;
}

Console.Write("Path to the SQL script: ");
var suppliedPath = Console.ReadLine();
if (string.IsNullOrWhiteSpace(suppliedPath))
{
    Console.Error.WriteLine("A SQL script path is required.");
    return 1;
}

var scriptPath = Path.GetFullPath(suppliedPath.Trim().Trim('"'));
if (!File.Exists(scriptPath))
{
    Console.Error.WriteLine($"SQL script not found: {scriptPath}");
    return 1;
}

Console.WriteLine($"[1/3] Reading {Path.GetFileName(scriptPath)}...");
var script = await File.ReadAllTextAsync(scriptPath);
if (string.IsNullOrWhiteSpace(script))
{
    Console.Error.WriteLine("The SQL script is empty.");
    return 1;
}

var requiresEmptyDatabase = script.Contains(
    "Fresh-install script refused: application tables already exist in public.",
    StringComparison.Ordinal);
var applicationTables = Regex.Matches(
        script,
        @"^\s*CREATE TABLE IF NOT EXISTS\s+(?<name>[a-z_][a-z0-9_]*)\s*\(",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
    .Select(match => match.Groups["name"].Value)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
if (requiresEmptyDatabase && applicationTables.Length == 0)
{
    Console.Error.WriteLine("Could not identify application tables in the fresh-install script; refusing to run it.");
    return 1;
}

Console.WriteLine($"Target database: {connection.Database} ({connection.Host}:{connection.Port})");
Console.Write("This may modify the database. Type the database name to continue: ");
if (!string.Equals(Console.ReadLine(), connection.Database, StringComparison.Ordinal))
{
    Console.Error.WriteLine("Confirmation did not match. No script was executed.");
    return 1;
}

Console.WriteLine("[2/3] Connecting to PostgreSQL...");
await using var database = new NpgsqlConnection(connection.ConnectionString);
await RunWithProgressAsync("Connecting", () => database.OpenAsync());

if (requiresEmptyDatabase)
{
    Console.WriteLine("Checking for existing application tables...");
    string[] existingTables = [];
    await RunWithProgressAsync(
        "Checking database",
        async () =>
        {
            existingTables = await FindExistingApplicationTablesAsync(database, applicationTables);
        });
    if (existingTables.Length > 0)
    {
        var previousColor = Console.ForegroundColor;
        try
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine(
                $"SKIPPED: '{connection.Database}' already contains application table(s): {string.Join(", ", existingTables)}.");
            Console.WriteLine("This script requires an empty database. No SQL was executed.");
        }
        finally
        {
            Console.ForegroundColor = previousColor;
        }

        return 1;
    }
}

Console.WriteLine("[3/3] Executing SQL script...");
await using var command = new NpgsqlCommand(script, database)
{
    CommandTimeout = 0
};
await RunWithProgressAsync("Executing script", () => command.ExecuteNonQueryAsync());

var originalColor = Console.ForegroundColor;
try
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"SUCCESS: SQL script executed against database '{connection.Database}'.");
}
finally
{
    Console.ForegroundColor = originalColor;
}

return 0;

static async Task RunWithProgressAsync(string label, Func<Task> operation)
{
    if (Console.IsOutputRedirected)
    {
        Console.WriteLine($"{label}...");
        await operation();
        Console.WriteLine($"{label} completed.");
        return;
    }

    var spinner = new[] { '|', '/', '-', '\\' };
    var stopwatch = Stopwatch.StartNew();
    var task = operation();
    var spinnerIndex = 0;
    while (!task.IsCompleted)
    {
        Console.Write($"\r{label} {spinner[spinnerIndex++ % spinner.Length]} {stopwatch.Elapsed:mm\\:ss}");
        await Task.WhenAny(task, Task.Delay(120));
    }

    await task;
    Console.WriteLine($"\r{label} completed in {stopwatch.Elapsed:mm\\:ss}.");
}

static async Task<string[]> FindExistingApplicationTablesAsync(
    NpgsqlConnection database,
    IReadOnlyCollection<string> applicationTables)
{
    const string query = """
        SELECT table_name
        FROM information_schema.tables
        WHERE table_schema = 'public'
          AND table_type = 'BASE TABLE'
          AND table_name = ANY (@tableNames)
        ORDER BY table_name;
        """;
    await using var command = new NpgsqlCommand(query, database);
    command.Parameters.AddWithValue("tableNames", applicationTables.ToArray());
    await using var reader = await command.ExecuteReaderAsync();
    var existingTables = new List<string>();
    while (await reader.ReadAsync())
        existingTables.Add(reader.GetString(0));
    return existingTables.ToArray();
}
