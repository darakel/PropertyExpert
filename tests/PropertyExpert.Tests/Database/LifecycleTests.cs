using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropertyExpert.Tests.Database;

public sealed class LifecycleTests
{
    [Test]
    public async Task RequiredDocumentsOpenTheRequestAndResubmissionReadsTheCurrentVersion()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        var input = IntakeTests.Order(documents: []);
        using var created = await client.PostAsJsonAsync(TestApplication.Requests, input);
        var path = created.Headers.Location!;

        using var partial = await Change(client, $"{path}/documents", created.Headers.ETag!.Tag,
            new { documents = new[] { "DamagePhoto" } });
        using var complete = await Change(client, $"{path}/documents", partial.Headers.ETag!.Tag,
            new { documents = new[] { "Invoice" } });
        using var replay = await client.PostAsJsonAsync(TestApplication.Requests, input);

        var order = await replay.Content.ReadFromJsonAsync<JsonElement>();
        var history = await client.GetFromJsonAsync<JsonElement>($"{path}/history");
        Assert.Multiple(() =>
        {
            Assert.That(partial.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(complete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replay.Headers.ETag, Is.EqualTo(complete.Headers.ETag));
            Assert.That(order.GetProperty("route").GetString(), Is.EqualTo("AutomaticReview"));
            Assert.That(order.GetProperty("status").GetString(), Is.EqualTo("Open"));
            Assert.That(history.GetArrayLength(), Is.EqualTo(3));
        });
    }

    [Test]
    public async Task VersionAndStatusChecksPrecedeUnsafeChanges()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var host = new TestApplication(db.ConnectionString);
        using var client = host.Client();
        using var anonymous = host.Client(null);
        using var created = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        var path = $"{created.Headers.Location}/transitions";
        var tag = created.Headers.ETag!.Tag;
        using var noKey = await Change(anonymous, path, null, new { action = "invalid" });
        using var noTag = await Change(client, path, null, new { action = "invalid" });
        using var stale = await Change(client, path, "\"9\"", new { action = "invalid" });
        using var invalid = await Change(client, path, tag, new { action = "invalid" });
        using var cannotComplete = await Change(client, path, tag, new { action = "Complete" });
        Assert.That(new[] { noKey, noTag, stale, invalid, cannotComplete }.Select(r => (int)r.StatusCode),
            Is.EqualTo(new[] { 401, 428, 412, 400, 409 }));
    }

    [Test]
    public async Task ParallelTransitionsOnSameEtagHaveExactlyOneWinner()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var first = new TestApplication(db.ConnectionString);
        using var second = new TestApplication(db.ConnectionString);
        using var a = first.Client();
        using var b = second.Client();
        using var created = await a.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        var path = $"{created.Headers.Location}/transitions";
        var tag = created.Headers.ETag!.Tag;
        var responses = await Task.WhenAll(Change(a, path, tag, new { action = "Start" }),
            Change(b, path, tag, new { action = "Cancel" }));

        Assert.That(responses.Select(r => (int)r.StatusCode), Is.EquivalentTo(new[] { 200, 412 }));
        foreach (var response in responses)
            response.Dispose();
    }

    private static async Task<HttpResponseMessage> Change(HttpClient client, string path, string? tag, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (tag is not null)
            request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await client.SendAsync(request);
    }
}