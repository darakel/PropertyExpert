using Dapper;
using Npgsql;

namespace PropertyExpert.Api.Intake;

public sealed record CountryRule(string CountryCode, string Currency, decimal Threshold, string[] AlwaysExpert)
{
    public CountryRule() : this("", "", 0, []) { }
}

public sealed record Tenant(Guid Id, string[] AlwaysExpert)
{
    public Tenant() : this(Guid.Empty, []) { }
}

public sealed class TenantAccess(NpgsqlDataSource dataSource)
{
    public async Task<Tenant?> Resolve(string? apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(apiKey))
            return null;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<Tenant>(new CommandDefinition("""
            SELECT id AS "Id", always_expert AS "AlwaysExpert"
            FROM assessment.corporations
            WHERE api_key = @apiKey
            """, new { apiKey }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyDictionary<string, CountryRule>> Rules(Tenant tenant,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rules = await connection.QueryAsync<CountryRule>(new CommandDefinition("""
            SELECT country.code AS "CountryCode", country.currency AS "Currency",
                   coalesce(config.expert_threshold, country.expert_threshold) AS "Threshold",
                   @AlwaysExpert AS "AlwaysExpert"
            FROM assessment.corporation_countries config
            JOIN assessment.countries country ON country.code = config.country_code
            WHERE config.corporation_id = @Id
            """, tenant, cancellationToken: cancellationToken));
        return rules.ToDictionary(rule => rule.CountryCode, StringComparer.Ordinal);
    }
}