using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace PropertyExpert.Tests.Database;

public sealed class IntakeTests
{
    public static object Order(string id = "ORD-1", decimal amount = 100, string[]? documents = null) => new
    {
        externalOrderId = id,
        countryCode = "DE",
        currency = "EUR",
        estimatedDamageAmount = amount,
        damageType = "Water",
        incidentDate = "2026-12-01",
        documents = documents ?? ["DamagePhoto", "Invoice"]
    };

    [Test]
    public async Task ParallelIntakeOnTwoHostsCreatesExactlyOneRequestAuditAndEvent()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var first = new TestApplication(db.ConnectionString);
        using var second = new TestApplication(db.ConnectionString);
        using var a = first.Client();
        using var b = second.Client();
        var responses = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => (i % 2 == 0 ? a : b).PostAsJsonAsync(TestApplication.Requests, Order())));

        var ids = await Task.WhenAll(responses.Select(async response =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()));
        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var count = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM assessment.requests), (SELECT count(*) FROM assessment.audit),
                   (SELECT count(*) FROM assessment.outbox)
            """, connection);
        await using var counts = await count.ExecuteReaderAsync();
        await counts.ReadAsync();
        Assert.Multiple(() =>
        {
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Created), Is.EqualTo(1));
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(11));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(1));
            Assert.That(new[] { counts.GetInt64(0), counts.GetInt64(1), counts.GetInt64(2) },
                Is.EqualTo(new long[] { 1, 1, 1 }));
        });
        foreach (var response in responses)
            response.Dispose();
    }

    [Test]
    public async Task NormalizedReplayAndConflictingInputAreDistinguished()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var first = await client.PostAsJsonAsync(TestApplication.Requests, Order(" ORD-1 ", 100.0m));
        using var replay = await client.PostAsJsonAsync(TestApplication.Requests,
            Order("ORD-1", 100.00m, ["Invoice", "DamagePhoto", "Invoice"]));
        using var conflict = await client.PostAsJsonAsync(TestApplication.Requests, Order(amount: 101));
        var problem = await conflict.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem.GetProperty("externalOrderId").GetString(), Is.EqualTo("ORD-1"));
            Assert.That(replay.Headers.ETag, Is.EqualTo(first.Headers.ETag));
        });
    }

    [Test]
    public async Task SameOrderIsAllowedForTwoTenantsButReadsAreIsolated()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var a = host.Client();
        using var b = host.Client("demo-key-b");
        using var created = await a.PostAsJsonAsync(TestApplication.Requests, Order());
        using var other = await b.PostAsJsonAsync(TestApplication.Requests, Order());
        using var foreign = await b.GetAsync(created.Headers.Location);
        using var history = await b.GetAsync($"{created.Headers.Location}/history");
        Assert.Multiple(() =>
        {
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(other.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(other.Headers.Location, Is.Not.EqualTo(created.Headers.Location));
            Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(history.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }
}