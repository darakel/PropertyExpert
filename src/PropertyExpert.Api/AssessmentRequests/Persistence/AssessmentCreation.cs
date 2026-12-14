using Dapper;
using Npgsql;

using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Persistence;

public sealed partial class AssessmentStore
{
    public async Task<(AssessmentRequest Assessment, bool Created)> Create(Guid corporation,
        IntakeSubmission input, RoutingDecision routing, DateTime now, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        var originalSubmission = input.CanonicalJson();
        var existing = await FindExternal(connection, corporation, input.ExternalOrderId, ct);
        if (existing is not null)
            return (existing, false);

        await using var transaction = await connection.BeginTransactionAsync(ct);
        var created = await connection.QuerySingleOrDefaultAsync<AssessmentRequest>(new CommandDefinition($"""
            INSERT INTO assessment.requests
                (id, corporation_id, external_order_id, country_code, original_submission, route,
                 status, routing_reason, documents, missing_documents, created_at_utc, updated_at_utc)
            VALUES (@id, @corporation, @ExternalOrderId, @CountryCode, @originalSubmission, @Route,
                    @InitialStatus, @Reason, @Documents, @MissingDocuments, @now, @now)
            ON CONFLICT (corporation_id, external_order_id) DO NOTHING
            RETURNING {Columns}
            """, new { id = Guid.NewGuid(), corporation, input.ExternalOrderId, input.CountryCode,
                originalSubmission, routing.Route, routing.InitialStatus, routing.Reason,
                input.Documents, routing.MissingDocuments, now }, transaction, cancellationToken: ct));

        if (created is not null)
            await AddHistory(connection, transaction, corporation, null, created, "RequestCreated", ct);

        await transaction.CommitAsync(ct);
        if (created is not null)
            return (created, true);

        existing = await FindExternal(connection, corporation, input.ExternalOrderId, ct)
            ?? throw new InvalidOperationException("The concurrent assessment could not be found.");
        return (existing, false);
    }

    private static Task<AssessmentRequest?> FindExternal(NpgsqlConnection connection, Guid corporation,
        string externalOrderId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<AssessmentRequest>(new CommandDefinition(
            $"SELECT {Columns} FROM assessment.requests WHERE corporation_id = @corporation AND external_order_id = @externalOrderId",
            new { corporation, externalOrderId }, cancellationToken: ct));
}