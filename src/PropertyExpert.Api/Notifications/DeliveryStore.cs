using Dapper;
using Npgsql;

namespace PropertyExpert.Api.Notifications;

public sealed record Delivery(Guid EventId, Guid RequestId, string EventType, DateTime OccurredAtUtc,
    string? WebhookUrl, int FailedAttempts, Guid DeliveryToken);

public sealed class DeliveryStore(NpgsqlDataSource dataSource)
{
    public async Task<Delivery?> Claim(Guid eventId, DateTime now, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var company = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            SELECT corporation.id
            FROM assessment.corporations corporation
            JOIN assessment.outbox event ON event.corporation_id = corporation.id
            WHERE event.event_id = @eventId
            FOR UPDATE OF corporation
            """, new { eventId }, transaction, cancellationToken: ct));

        if (company is null)
            return null;

        var delivery = await connection.QuerySingleOrDefaultAsync<Delivery>(new CommandDefinition("""
            UPDATE assessment.outbox event
            SET delivery_token = @token, delivery_until = @leaseEnd
            FROM assessment.corporations corporation
            WHERE event.event_id = @eventId AND corporation.id = @company
              AND event.status = 'Pending' AND event.next_attempt_at <= @now
              AND NOT EXISTS (
                  SELECT 1 FROM assessment.outbox active
                  WHERE active.corporation_id = @company AND active.delivery_until > @now
              )
            RETURNING event.event_id AS "EventId", event.request_id AS "RequestId", event.event_type AS "EventType",
                      event.occurred_at_utc AS "OccurredAtUtc", corporation.webhook_url AS "WebhookUrl",
                      event.failed_attempts AS "FailedAttempts", event.delivery_token AS "DeliveryToken"
            """, new { eventId, company, now, token = Guid.NewGuid(), leaseEnd = now.AddSeconds(30) },
            transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return delivery;
    }

    public async Task Finish(Delivery delivery, string status, int failures, string? error,
        DateTime due, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE assessment.outbox
            SET status = @status, failed_attempts = @failures, last_error = @error,
                next_attempt_at = @due, dispatch_after = @due, delivery_token = NULL, delivery_until = NULL
            WHERE event_id = @EventId AND delivery_token = @DeliveryToken
            """, new { delivery.EventId, delivery.DeliveryToken, status, failures, error, due },
            cancellationToken: ct));
    }
}