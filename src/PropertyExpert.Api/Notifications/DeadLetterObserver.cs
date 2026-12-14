using Dapper;
using Npgsql;
using Rebus.Bus;
using Rebus.Messages;
using Rebus.Retry;
using Rebus.Transport;

namespace PropertyExpert.Api.Notifications;

internal sealed class DeadLetterObserver(IErrorHandler next, NpgsqlDataSource dataSource, TimeProvider clock,
    ILogger<DeadLetterObserver> logger) : IErrorHandler, IInitializable
{
    public void Initialize()
    {
        if (next is IInitializable initializable)
            initializable.Initialize();
    }

    public async Task HandlePoisonMessage(TransportMessage message, ITransactionContext context,
        ExceptionInfo exception)
    {
        await next.HandlePoisonMessage(message, context, exception);
        if (!message.Headers.TryGetValue(Headers.MessageId, out var id) || !Guid.TryParse(id, out var eventId))
            return;

        await using var connection = await dataSource.OpenConnectionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        var changed = await connection.ExecuteAsync("""
            UPDATE assessment.outbox
            SET status = 'TransportFailed', last_error = 'Rebus error queue',
                delivery_token = NULL, delivery_until = NULL
            WHERE event_id = @eventId AND status = 'Pending'
              AND (delivery_until IS NULL OR delivery_until <= @now)
            """, new { eventId, now });
        if (changed > 0)
            logger.LogError("Webhook {EventId} is suspended in the Rebus error queue", eventId);
    }
}