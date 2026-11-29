using System.Text.Json;

namespace EnterpriseCore.Migrator;

/// <summary>
/// Configuración del migrador. La cadena de conexión se lee de entorno o de appsettings y nunca se
/// registra en logs ni en mensajes de error.
/// </summary>
public sealed class MigratorSettings
{
    public const string ConnectionStringEnvironmentVariable = "EnterpriseCore__MigrationConnectionString";

    public const string MigrationsDirectoryEnvironmentVariable = "EnterpriseCore__MigrationsDirectory";

    private const string ConnectionStringKey = "MigrationConnectionString";

    private const string MigrationsDirectoryKey = "MigrationsDirectory";

    private MigratorSettings(string connectionString, string migrationsDirectory)
    {
        ConnectionString = connectionString;
        MigrationsDirectory = migrationsDirectory;
    }

    public string ConnectionString { get; }

    public string MigrationsDirectory { get; }

    public static MigratorSettings Load(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var overrides = ParseArguments(arguments);

        var connectionString =
            FirstNonEmpty(Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable), ReadFromAppSettings(ConnectionStringKey));

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Falta la cadena de conexión de migración. Configura {ConnectionStringEnvironmentVariable} " +
                $"(equivalente a EnterpriseCore:MigrationConnectionString en appsettings).");
        }

        var migrationsDirectory = FirstNonEmpty(
            overrides.MigrationsDirectory,
            Environment.GetEnvironmentVariable(MigrationsDirectoryEnvironmentVariable),
            ReadFromAppSettings(MigrationsDirectoryKey));

        var resolvedDirectory = string.IsNullOrWhiteSpace(migrationsDirectory)
            ? DiscoverDefaultMigrationsDirectory()
            : Path.GetFullPath(migrationsDirectory);

        if (!Directory.Exists(resolvedDirectory))
        {
            throw new InvalidOperationException($"El directorio de migraciones no existe: {resolvedDirectory}");
        }

        return new MigratorSettings(connectionString, resolvedDirectory);
    }

    private static string DiscoverDefaultMigrationsDirectory()
    {
        var relative = Path.Combine("database", "enterprisecore", "migrations");

        var candidates = new List<string>
        {
            Path.Combine(Directory.GetCurrentDirectory(), relative),
            Path.Combine(AppContext.BaseDirectory, relative),
        };

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            candidates.Add(Path.Combine(directory.FullName, relative));
            directory = directory.Parent;
        }

        foreach (var candidate in candidates)
        {
            if (Directory.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        throw new InvalidOperationException(
            $"No se encontró el directorio '{relative}'. Indícalo con --migrations, {MigrationsDirectoryEnvironmentVariable} " +
            "o EnterpriseCore:MigrationsDirectory.");
    }

    private static ArgumentOverrides ParseArguments(string[] arguments)
    {
        string? migrationsDirectory = null;

        for (var index = 0; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            switch (argument)
            {
                case "--migrations":
                    if (index + 1 >= arguments.Length)
                    {
                        throw new InvalidOperationException("--migrations requiere una ruta de directorio.");
                    }

                    migrationsDirectory = arguments[++index];
                    break;

                case "--help":
                case "-h":
                    throw new InvalidOperationException(
                        "Uso: EnterpriseCore.Migrator [--migrations <directorio>]. " +
                        $"Cadena de conexión por {ConnectionStringEnvironmentVariable}.");

                default:
                    throw new InvalidOperationException($"Argumento no reconocido: {argument}");
            }
        }

        return new ArgumentOverrides(migrationsDirectory);
    }

    private static string? ReadFromAppSettings(string key)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"),
        };

        foreach (var candidate in candidates)
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(candidate));
            if (!document.RootElement.TryGetProperty("EnterpriseCore", out var section))
            {
                continue;
            }

            if (!section.TryGetProperty(key, out var value))
            {
                continue;
            }

            var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private sealed record ArgumentOverrides(string? MigrationsDirectory);
}
