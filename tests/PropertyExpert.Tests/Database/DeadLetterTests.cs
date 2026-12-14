using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using PropertyExpert.Api.Notifications;
using Rebus.Bus;
using Rebus.Messages;

namespace PropertyExpert.Tests.Database;

public sealed class DeadLetterTests
{
    [Test]
    public async Task RebusErrorQueueSuspendsEventWithoutCountingAnHttpFailure()
    {
        await using var db = await PostgreSqlRuntime.CreateDatabase();
        using var api = new TestApplication(db.ConnectionString);
        using var client = api.Client();
        using var created = await client.PostAsJsonAsync(TestApplication.Requests, IntakeTests.Order());
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        await using var connection = await PostgreSqlRuntime.Open(db.ConnectionString);
        await using var suppress = new NpgsqlCommand("""
            UPDATE assessment.outbox SET dispatch_after = now() + interval '10 minute' RETURNING event_id
            """, connection);
        var eventId = (Guid)(await suppress.ExecuteScalarAsync())!;
        var builder = Host.CreateApplicationBuilder();
        WorkerHost.Configure(builder.Services, db.ConnectionString);
        using var worker = builder.Build();
        await worker.StartAsync();
        try
        {
            var bus = worker.Services.GetRequiredService<IBus>();
            await bus.SendLocal(new UnhandledWorkerMessage(),
                new Dictionary<string, string> { [Headers.MessageId] = eventId.ToString("D") });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await using var status = new NpgsqlCommand(
                "SELECT status, failed_attempts FROM assessment.outbox WHERE event_id = $1", connection);
            status.Parameters.AddWithValue(eventId);
            while (!timeout.IsCancellationRequested)
            {
                await using var result = await status.ExecuteReaderAsync(timeout.Token);
                await result.ReadAsync(timeout.Token);
                if (result.GetString(0) == "TransportFailed")
                {
                    Assert.That(result.GetInt32(1), Is.Zero);
                    return;
                }
                await Task.Delay(50, timeout.Token);
            }

            Assert.Fail("Rebus did not move the message to the error queue.");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    public sealed record UnhandledWorkerMessage;
}