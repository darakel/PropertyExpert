using System.Globalization;

namespace PropertyExpert.Api.Intake;

public static partial class AssessmentEndpoints
{
    private static async Task<IResult> List(HttpContext context, TenantAccess access,
        AssessmentStore store, CursorCodec cursors, TimeProvider clock)
    {
        var tenant = await Authorize(context, access);
        if (tenant is null)
            return Unauthorized();

        var query = context.Request.Query;
        var now = clock.GetUtcNow();
        AssessmentCursor? cursor = null;
        var ttl = 30;
        if (query.TryGetValue("cursor", out var raw))
        {
            cursor = cursors.Decode(raw.ToString());
            if (cursor is null || cursor.Tenant != tenant.Id || query.ContainsKey("cursorTtlMinutes"))
                return Problem(400, "invalid_cursor", "The cursor is invalid for this request.");
            if (cursor.ExpiresAt <= now)
                return Problem(400, "cursor_expired", "Start a new traversal without the cursor.");
        }
        else if (query.TryGetValue("cursorTtlMinutes", out var minutes)
                 && (!int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out ttl)
                     || ttl is < 1 or > 120))
        {
            return Problem(400, "invalid_filter", "cursorTtlMinutes must be between 1 and 120.");
        }

        if (!PageFilter.TryRead(query, cursor?.Filter, out var filters))
            return Problem(400, "invalid_filter", "A filter is invalid or does not match the cursor.");
        if (cursor is null && filters.CountryCode is not null
            && !(await access.Rules(tenant, context.RequestAborted)).ContainsKey(filters.CountryCode))
            return Problem(400, "invalid_filter", "The country is not configured for this corporation.");

        var results = await store.Page(tenant.Id, filters, cursor?.Position, context.RequestAborted);
        string? nextCursor = null;
        if (results.Length > filters.PageSize)
        {
            var last = results[filters.PageSize - 1];
            nextCursor = cursors.Encode(new(tenant.Id, filters,
                new(last.Id, last.CreatedAtUtc, last.PageSnapshot!), cursor?.ExpiresAt ?? now.AddMinutes(ttl)));
        }

        return Results.Ok(new { items = results.Take(filters.PageSize).Select(item => item.Representation()), nextCursor });
    }
}