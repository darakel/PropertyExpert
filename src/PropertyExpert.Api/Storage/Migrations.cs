using DbUp;
using Npgsql;

namespace PropertyExpert.Api.Storage;

public static class Migrations
{
    public static void Apply(string connectionString, bool seedDemo = false)
    {
        using var guard = new NpgsqlConnection(connectionString);
        guard.Open();
        using var migrationLock = new NpgsqlCommand("select pg_advisory_lock(81150811)", guard);
        migrationLock.ExecuteNonQuery();

        var result = DeployChanges.To.PostgresqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(typeof(Migrations).Assembly,
                resource => resource.StartsWith("PropertyExpert.Api.Storage.Sql.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .LogToConsole()
            .Build().PerformUpgrade();

        if (!result.Successful)
            throw new InvalidOperationException("The database migration failed.", result.Error);

        if (seedDemo)
        {
            using var seed = typeof(Migrations).Assembly
                .GetManifestResourceStream("PropertyExpert.Api.Storage.DemoSeed.sql")
                ?? throw new InvalidOperationException("The demo seed was not embedded.");
            using var reader = new StreamReader(seed);
            using var command = new NpgsqlCommand(reader.ReadToEnd(), guard);
            command.ExecuteNonQuery();
        }
    }
}