using DbUp;
using Npgsql;

namespace PropertyExpert.Api.Storage;

public static class Migrations
{
    public static void Apply(string connectionString)
    {
        using var guard = new NpgsqlConnection(connectionString);
        guard.Open();
        using var migrationLock = new NpgsqlCommand("select pg_advisory_lock(81150811)", guard);
        migrationLock.ExecuteNonQuery();

        var result = DeployChanges.To.PostgresqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(typeof(Migrations).Assembly)
            .WithTransactionPerScript()
            .LogToConsole()
            .Build().PerformUpgrade();

        if (!result.Successful)
            throw new InvalidOperationException("The database migration failed.", result.Error);
    }
}