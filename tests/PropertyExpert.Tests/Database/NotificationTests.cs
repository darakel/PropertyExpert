using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using PropertyExpert.Api.Notifications;

namespace PropertyExpert.Tests.Database;

public sealed class NotificationTests
{
    [Test]
    public async Task FiveHttpFailuresArePersistedWithTheConfiguredDelays()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var api = new TestApplication(db.ConnectionString);
        using var a = api.Client();
        using var created = await a.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var find = new NpgsqlCommand("SELECT event_id, occurred_at_utc FROM assessment.outbox", connection);
        await using var reader = await find.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        var id = reader.GetGuid(0);
        var clock = new AdjustableClock(new DateTimeOffset(reader.GetDateTime(1)));
        await reader.DisposeAsync();

        var attempts = 0;
        var client = new WebhookClient((_, _) =>
        {
            attempts++;
            return Task.FromResult(WebhookClient.Reply(HttpStatusCode.ServiceUnavailable));
        });
        await using var source = NpgsqlDataSource.Create(db.ConnectionString);
        var handler = new WebhookHandler(new DeliveryStore(source), client, clock,
            new WorkerLifetime(), NullLogger<WebhookHandler>.Instance);
        int[] delays = [5, 15, 45, 120];
        for (var index = 0; index < 5; index++)
        {
            await handler.Handle(new(id));
            if (index < delays.Length)
            {
                await handler.Handle(new(id));
                Assert.That(attempts, Is.EqualTo(index + 1), "Duplicate delivery before the due time must be ignored.");
                await using var query = new NpgsqlCommand("SELECT next_attempt_at FROM assessment.outbox", connection);
                var actual = (DateTime)(await query.ExecuteScalarAsync())!;
                Assert.That(actual, Is.EqualTo(clock.Now.UtcDateTime.AddSeconds(delays[index])));
                clock.Now += TimeSpan.FromSeconds(delays[index]);
            }
        }

        await handler.Handle(new(id));
        await using var status = new NpgsqlCommand("SELECT status, failed_attempts FROM assessment.outbox", connection);
        await using var result = await status.ExecuteReaderAsync();
        Assert.That(await result.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(attempts, Is.EqualTo(5));
            Assert.That(result.GetString(0), Is.EqualTo("Failed"));
            Assert.That(result.GetInt32(1), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task RebusDeliversCommittedEventsForBWhileAIsWaitingAcrossTwoWorkers()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var api = new TestApplication(db.ConnectionString);
        using var a = api.Client();
        using var b = api.Client("demo-key-b");
        using var createdA = await a.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("a-one"));
        using var backlogA = await a.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("a-two"));
        Assert.That(backlogA.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var startedA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seenB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aCalls = 0;
        var receiver = new WebhookClient(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/a", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref aCalls);
                startedA.TrySetResult();
                await releaseA.Task.WaitAsync(ct);
            }
            else
                seenB.TrySetResult();
            return WebhookClient.Reply(HttpStatusCode.NoContent);
        });

        using var workerOne = Worker(db, receiver);
        using var workerTwo = Worker(db, receiver);
        try
        {
            await workerOne.StartAsync();
            await workerTwo.StartAsync();
            await startedA.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var createdB = await b.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order("b-one"));
            Assert.That(createdB.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            await seenB.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.That(Volatile.Read(ref aCalls), Is.EqualTo(1));
        }
        finally
        {
            releaseA.TrySetResult();
            await workerOne.StopAsync();
            await workerTwo.StopAsync();
        }
    }

    private static IHost Worker(TestDatabase db, IHttpClientFactory receiver)
    {
        var builder = Host.CreateApplicationBuilder();
        WorkerHost.Configure(builder.Services, db.ConnectionString);
        builder.Services.AddSingleton(receiver);
        return builder.Build();
    }
}