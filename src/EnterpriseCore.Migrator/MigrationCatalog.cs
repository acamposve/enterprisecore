using System.Security.Cryptography;
using System.Text;

namespace EnterpriseCore.Migrator;

/// <summary>
/// Migración SQL leída del disco, con checksum para detectar que un script ya aplicado fue modificado.
/// </summary>
public sealed record MigrationFile(string Name, string FullPath, string Sql, string Checksum);

public static class MigrationCatalog
{
    public static IReadOnlyList<MigrationFile> Load(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"El directorio de migraciones no existe: {directory}");
        }

        var paths = Directory
            .GetFiles(directory, "*.sql", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (paths.Length == 0)
        {
            throw new InvalidOperationException($"No hay migraciones *.sql en {directory}");
        }

        var migrations = new List<MigrationFile>(paths.Length);
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);
            if (!names.Add(name))
            {
                throw new InvalidOperationException($"Nombre de migración duplicado: {name}");
            }

            var bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0)
            {
                throw new InvalidOperationException($"La migración {name} está vacía.");
            }

            var sql = Encoding.UTF8.GetString(bytes);
            var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            migrations.Add(new MigrationFile(name, path, sql, checksum));
        }

        return migrations;
    }
}
