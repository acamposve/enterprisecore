using EnterpriseCore.Migrator;

try
{
    var settings = MigratorSettings.Load(args);
    var migrations = MigrationCatalog.Load(settings.MigrationsDirectory);

    Console.WriteLine($"Migraciones encontradas: {migrations.Count} en {settings.MigrationsDirectory}");

    var runner = new SqlMigrationRunner(settings.ConnectionString, Console.WriteLine);
    var applied = await runner.RunAsync(migrations, CancellationToken.None);

    Console.WriteLine($"Migraciones aplicadas en esta ejecución: {applied}.");
    return 0;
}
catch (MigrationLockUnavailableException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}
catch (Exception exception) when (exception is not OperationCanceledException)
{
    // Punto de entrada de la consola: no oculta el fallo (imprime el error completo y devuelve código 1);
    // simplemente evita un volcado sin contexto de proceso. La cadena de conexión nunca forma parte de
    // estos mensajes.
    Console.Error.WriteLine($"Fallo aplicando migraciones: {exception}");
    return 1;
}
