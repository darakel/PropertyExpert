using Dapper;
using Npgsql;
using Rebus.Bus;
using Rebus.Messages;

namespace PropertyExpert.Api.Notifications;

public sealed record DeliverEvent(Guid EventId);

public sealed class OutboxRelay(NpgsqlDataSource dataSource, IBus bus, TimeProvider clock,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var id = await Claim(stoppingToken);
                if (id is not null)
                {
                    await bus.SendLocal(new DeliverEvent(id.Value),
                        new Dictionary<string, string> { [Headers.MessageId] = id.Value.ToString("D") });
                    continue;
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Outbox handoff failed; the claim expires automatically");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), clock, stoppingToken);
        }
    }

    private async Task<Guid?> Claim(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            WITH candidate AS (
                SELECT candidate_event.event_id
                FROM assessment.corporations corporation
                CROSS JOIN LATERAL (
                    SELECT event_id, next_attempt_at, occurred_at_utc
                    FROM assessment.outbox
                    WHERE corporation_id = corporation.id AND status = 'Pending'
                      AND next_attempt_at <= @now AND dispatch_after <= @now
                      AND (delivery_until IS NULL OR delivery_until <= @now)
                    ORDER BY next_attempt_at, occurred_at_utc, event_id
                    LIMIT 1
                ) candidate_event
                WHERE NOT EXISTS (
                    SELECT 1 FROM assessment.outbox busy
                    WHERE busy.corporation_id = corporation.id AND busy.status = 'Pending'
                      AND busy.next_attempt_at <= @now
                      AND (busy.dispatch_after > @now OR busy.delivery_until > @now)
                )
                ORDER BY candidate_event.next_attempt_at, candidate_event.occurred_at_utc, candidate_event.event_id
                LIMIT 1
                FOR UPDATE OF corporation SKIP LOCKED
            )
            UPDATE assessment.outbox event
            SET dispatch_after = @leaseEnd
            FROM candidate
            WHERE event.event_id = candidate.event_id AND event.status = 'Pending'
              AND event.next_attempt_at <= @now AND event.dispatch_after <= @now
              AND (event.delivery_until IS NULL OR event.delivery_until <= @now)
            RETURNING event.event_id
            """, new { now, leaseEnd = now.AddSeconds(30) }, cancellationToken: ct));
    }
}