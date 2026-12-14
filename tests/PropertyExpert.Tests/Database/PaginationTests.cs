using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace PropertyExpert.Tests.Database;

public sealed class PaginationTests
{
    [TestCase(-1)]
    [TestCase(1)]
    public async Task EarlierOrLaterSortPositionDoesNotAdmitLateCommits(int seconds)
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var first = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("one"));
        using var second = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("two"));
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var transaction = await connection.BeginTransactionAsync();
        await using var insert = new NpgsqlCommand("""
            INSERT INTO assessment.requests
                (id, corporation_id, external_order_id, country_code, original_submission, route,
                 status, routing_reason, documents, missing_documents, created_at_utc, updated_at_utc)
            SELECT gen_random_uuid(), corporation_id, 'late', country_code, original_submission, route,
                   status, routing_reason, documents, missing_documents,
                   created_at_utc + ($1 * interval '1 second'), updated_at_utc
            FROM assessment.requests WHERE external_order_id = 'one'
            """, connection, transaction);
        insert.Parameters.AddWithValue(seconds);
        await insert.ExecuteNonQueryAsync();

        var pageOne = await client.GetFromJsonAsync<JsonElement>($"{TestApplication.Requests}?pageSize=1");
        await transaction.CommitAsync();
        var cursor = pageOne.GetProperty("nextCursor").GetString();
        Assert.That(cursor, Is.Not.Null);
        var pageTwo = await client.GetFromJsonAsync<JsonElement>($"{TestApplication.Requests}?cursor={cursor}");
        var refreshed = await client.GetFromJsonAsync<JsonElement>(TestApplication.Requests);

        Assert.Multiple(() =>
        {
            Assert.That(Ids(pageOne).Concat(Ids(pageTwo)), Is.EquivalentTo(new[] { "one", "two" }));
            Assert.That(pageTwo.GetProperty("nextCursor").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(Ids(refreshed), Is.EquivalentTo(new[] { "one", "two", "late" }));
        });
    }

    [Test]
    public async Task CursorExpiryAndTenantBindingAreEnforced()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var foreign = host.Client("demo-key-b");
        using var first = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("one"));
        using var second = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("two"));
        var page = await client.GetFromJsonAsync<JsonElement>($"{TestApplication.Requests}?pageSize=1&cursorTtlMinutes=1");
        var cursor = page.GetProperty("nextCursor").GetString();
        using var wrong = await foreign.GetAsync($"{TestApplication.Requests}?cursor={cursor}");
        host.Advance(TimeSpan.FromMinutes(1));
        using var expired = await client.GetAsync($"{TestApplication.Requests}?cursor={cursor}");
        var problem = await expired.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem.GetProperty("code").GetString(), Is.EqualTo("cursor_expired"));
        });
    }

    [Test]
    public async Task FractionalBoundKeepsInclusiveFromAndExclusiveToAtDatabasePrecision()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var result = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        const string tickAfter = "2026-12-13T12:00:00.0000001Z";
        var from = await client.GetFromJsonAsync<JsonElement>($"{TestApplication.Requests}?createdFrom={tickAfter}");
        var to = await client.GetFromJsonAsync<JsonElement>($"{TestApplication.Requests}?createdTo={tickAfter}");
        Assert.Multiple(() =>
        {
            Assert.That(Ids(from), Is.Empty);
            Assert.That(Ids(to), Is.EqualTo(new[] { "ORD-1" }));
        });
    }

    private static IEnumerable<string> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("externalOrderId").GetString()!);
}