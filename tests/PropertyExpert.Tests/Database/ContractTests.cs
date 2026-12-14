using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace PropertyExpert.Tests.Database;

public sealed class ContractTests
{
    [Test]
    public async Task AuthenticationPrecedesJsonParsingAndMalformedPayloadHasProblemDetails()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var anonymous = host.Client(null);
        using var client = host.Client();
        using var invalid = await anonymous.PostAsync(TestApplication.Requests, Malformed());
        using var malformed = await client.PostAsync(TestApplication.Requests, Malformed());
        var problem = await malformed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(malformed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem.GetProperty("errors").TryGetProperty("body", out _), Is.True);
        });

        static StringContent Malformed() => new("{", Encoding.UTF8, "application/json");
    }

    [Test]
    public async Task NewRoutingConfigurationDoesNotRewriteAnExistingOrder()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var first = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("first"));
        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var update = new NpgsqlCommand(
            "UPDATE assessment.countries SET expert_threshold = 1 WHERE code = 'DE'", connection);
        await update.ExecuteNonQueryAsync();

        using var second = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("next"));
        var existing = await client.GetFromJsonAsync<JsonElement>(first.Headers.Location);
        var created = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(existing.GetProperty("route").GetString(), Is.EqualTo("AutomaticReview"));
            Assert.That(created.GetProperty("route").GetString(), Is.EqualTo("ExpertReview"));
        });
    }

    [Test]
    public async Task FailedOutboxInsertRollsBackNewRequestAndAudit()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var reject = new NpgsqlCommand(
            "ALTER TABLE assessment.outbox ADD CHECK (event_type <> 'AssessmentCreated')", connection);
        await reject.ExecuteNonQueryAsync();

        using var failed = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        await using var count = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM assessment.requests) + (SELECT count(*) FROM assessment.audit)
            """, connection);
        var persisted = await count.ExecuteScalarAsync();
        Assert.Multiple(() =>
        {
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(persisted, Is.EqualTo(0L));
        });
    }

    [Test]
    public async Task DocumentLimitIncludesDuplicateEntriesAlreadyStored()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        var input = IntakeTests.Order(documents: Enumerable.Repeat("Invoice", 19).ToArray());
        using var created = await client.PostAsJsonAsync(TestApplication.Requests, input);
        var path = $"{created.Headers.Location}/documents";
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { documents = new[] { "DamagePhoto", "Invoice" } })
        };
        request.Headers.IfMatch.Add(created.Headers.ETag!);
        using var rejected = await client.SendAsync(request);
        var stored = await client.GetFromJsonAsync<JsonElement>(created.Headers.Location);

        Assert.Multiple(() =>
        {
            Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(stored.GetProperty("documents").GetArrayLength(), Is.EqualTo(19));
            Assert.That(stored.GetProperty("status").GetString(), Is.EqualTo("AwaitingDocuments"));
        });
    }
}