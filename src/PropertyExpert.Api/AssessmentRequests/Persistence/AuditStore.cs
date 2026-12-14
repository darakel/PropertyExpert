using Dapper;
using Npgsql;

using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Persistence;

public sealed record AuditEntry(DateTime OccurredAtUtc, string Trigger, string? FromStatus,
    string ToStatus, string? FromRoute, string ToRoute);

public sealed partial class AssessmentStore
{
    private static async Task AddHistory(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid corporation, AssessmentRequest? before, AssessmentRequest after, string trigger, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO assessment.audit
                (request_id, version, occurred_at_utc, trigger, from_status, to_status, from_route, to_route)
            VALUES (@Id, @Version, @UpdatedAtUtc, @trigger, @fromStatus, @Status, @fromRoute, @Route)
            """, new { after.Id, after.Version, after.UpdatedAtUtc, trigger, fromStatus = before?.Status,
                after.Status, fromRoute = before?.Route, after.Route }, transaction, cancellationToken: ct));

        if (before is not null && before.Status == after.Status)
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO assessment.outbox
                (event_id, corporation_id, request_id, event_type, occurred_at_utc, next_attempt_at, dispatch_after)
            VALUES (@eventId, @corporation, @Id, @eventType, @UpdatedAtUtc, @UpdatedAtUtc, @UpdatedAtUtc)
            """, new { eventId = Guid.NewGuid(), corporation, after.Id,
                eventType = before is null ? "AssessmentCreated" : "AssessmentStatusChanged",
                after.UpdatedAtUtc }, transaction, cancellationToken: ct));
    }

    public async Task<IEnumerable<AuditEntry>> History(Guid corporation, Guid id, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        return await connection.QueryAsync<AuditEntry>(new CommandDefinition("""
            SELECT audit.occurred_at_utc AS "OccurredAtUtc", audit.trigger AS "Trigger",
                   audit.from_status AS "FromStatus", audit.to_status AS "ToStatus",
                   audit.from_route AS "FromRoute", audit.to_route AS "ToRoute"
            FROM assessment.audit audit
            JOIN assessment.requests request ON request.id = audit.request_id
            WHERE request.corporation_id = @corporation AND request.id = @id
            ORDER BY audit.version
            """, new { corporation, id }, cancellationToken: ct));
    }
}