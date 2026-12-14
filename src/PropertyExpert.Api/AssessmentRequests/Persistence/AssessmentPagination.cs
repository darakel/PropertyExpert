using Dapper;

using PropertyExpert.Api.AssessmentRequests.Application;
using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Persistence;

internal sealed record AssessmentPageRow : AssessmentRequest
{
    public string PageSnapshot { get; init; } = "";
}

public sealed partial class AssessmentStore
{
    internal async Task<AssessmentPageRow[]> Page(Guid corporation, PageFilter filter, CursorPosition? position,
        CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<AssessmentPageRow>(new CommandDefinition($"""
            WITH boundary AS (
                SELECT COALESCE(CAST(@snapshot AS pg_snapshot), pg_current_snapshot()) AS value
            )
            SELECT {Columns}, boundary.value::text AS "PageSnapshot"
            FROM assessment.requests CROSS JOIN boundary
            WHERE corporation_id = @corporation
              AND pg_visible_in_snapshot(created_xid, boundary.value)
              AND (CAST(@Status AS text) IS NULL OR status = @Status)
              AND (CAST(@Route AS text) IS NULL OR route = @Route)
              AND (CAST(@CountryCode AS text) IS NULL OR country_code = @CountryCode)
              AND (CAST(@CreatedFrom AS timestamptz) IS NULL OR created_at_utc >= @CreatedFrom)
              AND (CAST(@CreatedTo AS timestamptz) IS NULL OR created_at_utc < @CreatedTo)
              AND (CAST(@afterTime AS timestamptz) IS NULL OR (created_at_utc, id) < (@afterTime, @afterId))
            ORDER BY created_at_utc DESC, id DESC
            LIMIT @limit
            """, new { corporation, filter.Status, filter.Route, filter.CountryCode, filter.CreatedFrom,
                filter.CreatedTo, snapshot = position?.Snapshot, afterTime = position?.CreatedAtUtc,
                afterId = position?.Id, limit = filter.PageSize + 1 }, cancellationToken: ct));
        return rows.ToArray();
    }
}