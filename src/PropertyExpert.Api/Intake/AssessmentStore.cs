using Dapper;
using Npgsql;

namespace PropertyExpert.Api.Intake;

public sealed record AssessmentRequest(Guid Id, string ExternalOrderId, string CountryCode, string Status,
    string Route, string RoutingReason, string[] MissingDocuments, string[] Documents,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, long Version, string OriginalSubmission)
{
    public AssessmentRequest() : this(Guid.Empty, "", "", "", "", "", [], [], default, default, 0, "") { }

    public string? PageSnapshot { get; init; }

    public string ETag => $"\"{Version}\"";

    public AssessmentResource Representation() => new(Id, ExternalOrderId, CountryCode, Status, Route,
        RoutingReason, MissingDocuments, Documents, CreatedAtUtc, UpdatedAtUtc, ETag);
}

public sealed partial class AssessmentStore(NpgsqlDataSource dataSource)
{
    private readonly NpgsqlDataSource source = dataSource;
    private const string Columns = """
        id AS "Id", external_order_id AS "ExternalOrderId", country_code AS "CountryCode",
        status AS "Status", route AS "Route", routing_reason AS "RoutingReason",
        missing_documents AS "MissingDocuments", documents AS "Documents",
        created_at_utc AS "CreatedAtUtc", updated_at_utc AS "UpdatedAtUtc", version AS "Version",
        original_submission AS "OriginalSubmission"
        """;

    public async Task<AssessmentRequest?> Get(Guid corporation, Guid id, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<AssessmentRequest>(new CommandDefinition(
            $"SELECT {Columns} FROM assessment.requests WHERE corporation_id = @corporation AND id = @id",
            new { corporation, id }, cancellationToken: ct));
    }
}