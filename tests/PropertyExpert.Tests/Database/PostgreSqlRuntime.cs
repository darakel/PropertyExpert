using Npgsql;
using PropertyExpert.Api.Storage;
using Testcontainers.PostgreSql;

namespace PropertyExpert.Tests.Database;

[SetUpFixture]
public sealed class PostgreSqlRuntime
{
    private static readonly PostgreSqlContainer Container =
        new PostgreSqlBuilder("docker.io/library/postgres:18.7").Build();

    [OneTimeSetUp]
    public async Task Start()
    {
        await Container.StartAsync();
        Migrations.Apply(Container.GetConnectionString());
    }

    [OneTimeTearDown]
    public async Task Stop() => await Container.DisposeAsync();

    public static async Task<TestDatabase> CreateDatabase()
    {
        var name = $"test_{Guid.NewGuid():N}";
        var admin = Container.GetConnectionString();
        await using (var connection = await Open(admin))
        await using (var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection))
            await command.ExecuteNonQueryAsync();

        var isolated = new NpgsqlConnectionStringBuilder(admin) { Database = name, Pooling = false };
        var database = new TestDatabase(admin, name, isolated.ConnectionString);
        try
        {
            Migrations.Apply(database.ConnectionString, seedDemo: true);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    internal static async Task<NpgsqlConnection> Open(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}

public sealed record TestDatabase(string AdminConnection, string Name, string ConnectionString) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await using var connection = await PostgreSqlRuntime.Open(AdminConnection);
        await using var command = new NpgsqlCommand($"DROP DATABASE {Name} WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}