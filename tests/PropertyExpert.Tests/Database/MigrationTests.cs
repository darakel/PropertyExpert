using Npgsql;
using PropertyExpert.Api.Storage;

namespace PropertyExpert.Tests.Database;

[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MigrationTests
{
    [TestCase("DE", 5000)]
    [TestCase("US", 15000)]
    public async Task DemoSeedAndMigrationsAreRepeatable(string country, int expectedThreshold)
    {
        await using var database = await PostgreSqlRuntime.CreateDatabase();
        Migrations.Apply(database.ConnectionString, seedDemo: true);

        await using var connection = await PostgreSqlRuntime.Open(database.ConnectionString);
        await using var threshold = new NpgsqlCommand("""
            SELECT coalesce(config.expert_threshold, country.expert_threshold)
            FROM assessment.corporation_countries config
            JOIN assessment.countries country ON country.code = config.country_code
            JOIN assessment.corporations corporation ON corporation.id = config.corporation_id
            WHERE corporation.name = 'B' AND country.code = $1
            """, connection);
        threshold.Parameters.AddWithValue(country);
        var actualThreshold = await threshold.ExecuteScalarAsync();
        await using var count = new NpgsqlCommand("SELECT count(*) FROM assessment.corporations", connection);
        var corporations = await count.ExecuteScalarAsync();

        Assert.Multiple(() =>
        {
            Assert.That(actualThreshold, Is.EqualTo(expectedThreshold));
            Assert.That(corporations, Is.EqualTo(2L));
        });
    }
}