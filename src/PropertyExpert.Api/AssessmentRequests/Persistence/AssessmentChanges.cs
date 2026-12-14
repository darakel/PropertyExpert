using Dapper;

using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Persistence;

public sealed partial class AssessmentStore
{
    public async Task<AssessmentRequest?> Update(Guid corporation, AssessmentRequest before, AssessmentRequest desired,
        string trigger, DateTime now, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var after = await connection.QuerySingleOrDefaultAsync<AssessmentRequest>(new CommandDefinition($"""
            UPDATE assessment.requests
            SET status = @Status, route = @Route, routing_reason = @RoutingReason,
                documents = @Documents, missing_documents = @MissingDocuments,
                updated_at_utc = @now, version = version + 1
            WHERE corporation_id = @corporation AND id = @Id AND version = @Version
            RETURNING {Columns}
            """, new { corporation, before.Id, before.Version, desired.Status, desired.Route,
                desired.RoutingReason, desired.Documents, desired.MissingDocuments, now },
            transaction, cancellationToken: ct));

        if (after is null)
            return null;

        await AddHistory(connection, transaction, corporation, before, after, trigger, ct);
        await transaction.CommitAsync(ct);
        return after;
    }
}