using Microsoft.Data.Sqlite;

var command = args.FirstOrDefault(static arg => !arg.StartsWith("--", StringComparison.Ordinal));
var environment = GetOption(args, "--env") == "prod" ? "prod" : "dev";
var database = environment == "prod" ? "prod.db" : "dev.db";
var configuration = LoadConfiguration();

if (command is "show-config")
{
    PrintConfiguration(configuration, database);
    return;
}

if (command is "validate-config")
{
    ValidateConfiguration(configuration);
    Console.WriteLine("Configuration is valid: required values use FAKE- prefixes.");
    return;
}

await using var connection = new SqliteConnection($"Data Source={database}");
await connection.OpenAsync();

if (command is "reset")
{
    await using var reset = new SqliteCommand(
        "PRAGMA foreign_keys=OFF; DROP TABLE IF EXISTS room_blocks; DROP TABLE IF EXISTS billing_lines; "
            + "DROP TABLE IF EXISTS billing_runs; DROP TABLE IF EXISTS bookings; "
            + "DROP TABLE IF EXISTS rooms; DROP TABLE IF EXISTS users; "
            + "DROP TABLE IF EXISTS cost_centers; DROP TABLE IF EXISTS offices; "
            + "DROP TABLE IF EXISTS schema_migrations;",
        connection
    );
    await reset.ExecuteNonQueryAsync();
    Console.WriteLine($"reset {database}");
    return;
}

var queryIndex = Array.IndexOf(args, "query");
if (queryIndex >= 0 && queryIndex + 1 < args.Length)
{
    await using var query = new SqliteCommand(
        string.Join(' ', args[(queryIndex + 1)..]),
        connection
    );
    await using var reader = await query.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        for (var index = 0; index < reader.FieldCount; index++)
            Console.Write($"{reader.GetName(index)}={reader.GetValue(index)} ");
        Console.WriteLine();
    }
    return;
}

Console.WriteLine("Usage: query <sql>|show-config|validate-config|reset --env dev|prod");

static string? GetOption(string[] arguments, string name)
{
    var index = Array.IndexOf(arguments, name);
    return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
}

static Dictionary<string, string> LoadConfiguration()
{
    var path = FindEnvironmentFile();
    var values = new Dictionary<string, string>(StringComparer.Ordinal);
    if (path is null)
        return values;

    foreach (var line in File.ReadLines(path))
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            continue;
        var separator = trimmed.IndexOf('=');
        if (separator <= 0)
            continue;
        var key = trimmed[..separator].Trim();
        var value = trimmed[(separator + 1)..].Trim().Trim('"', '\'');
        values[key] = value;
    }
    return values;
}

static string? FindEnvironmentFile()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (directory is not null)
    {
        var path = Path.Combine(directory.FullName, ".env");
        if (File.Exists(path))
            return path;
        directory = directory.Parent;
    }
    return null;
}

static string DisplayValue(IReadOnlyDictionary<string, string> configuration, string key)
{
    if (!configuration.TryGetValue(key, out var value))
        return "[MISSING]";
    return value.StartsWith("FAKE-", StringComparison.Ordinal) ? value : "[REDACTED]";
}

static void PrintConfiguration(IReadOnlyDictionary<string, string> configuration, string database)
{
    Console.WriteLine($"PAYMENTS_API_KEY={DisplayValue(configuration, "PAYMENTS_API_KEY")}");
    Console.WriteLine($"SMTP_PASSWORD={DisplayValue(configuration, "SMTP_PASSWORD")}");
    Console.WriteLine($"PROD_DB_CONNECTION={DisplayValue(configuration, "PROD_DB_CONNECTION")}");
    Console.WriteLine($"Connection=Data Source={database}");
}

static void ValidateConfiguration(IReadOnlyDictionary<string, string> configuration)
{
    var required = new[] { "PAYMENTS_API_KEY", "SMTP_PASSWORD", "PROD_DB_CONNECTION" };
    var invalid = required
        .Where(key =>
            !configuration.TryGetValue(key, out var value)
            || !value.StartsWith("FAKE-", StringComparison.Ordinal)
        )
        .ToArray();
    if (invalid.Length > 0)
        throw new InvalidOperationException(
            $"Configuration values must start with FAKE-: {string.Join(", ", invalid)}"
        );
}
