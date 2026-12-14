using System.Globalization;

namespace PropertyExpert.Api.Intake;

internal sealed record PageFilter(string? Status, string? Route, string? CountryCode, DateTime? CreatedFrom,
    DateTime? CreatedTo, int PageSize)
{
    private static readonly string[] Statuses = ["AwaitingDocuments", "Open", "InReview", "Completed", "Cancelled"];
    private static readonly string[] Routes = ["AutomaticReview", "ExpertReview", "ManualReview"];
    private static readonly string[] UtcFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
    ];

    public static bool TryRead(IQueryCollection query, PageFilter? previous, out PageFilter filter)
    {
        var status = query.TryGetValue("status", out var s) ? s.ToString() : previous?.Status;
        var route = query.TryGetValue("route", out var r) ? r.ToString() : previous?.Route;
        var country = query.TryGetValue("countryCode", out var c) ? c.ToString() : previous?.CountryCode;
        var size = previous?.PageSize ?? 50;
        filter = null!;
        if ((status is not null && !Statuses.Contains(status)) || (route is not null && !Routes.Contains(route))
            || (country is not null && (country.Length != 2 || country.Any(ch => ch is < 'A' or > 'Z')))
            || (query.TryGetValue("pageSize", out var p) &&
                (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size is < 1 or > 100))
            || !ReadTime(query, "createdFrom", previous?.CreatedFrom, out var from)
            || !ReadTime(query, "createdTo", previous?.CreatedTo, out var to))
            return false;

        filter = new(status, route, country, from, to, size);
        return previous is null || previous == filter;
    }

    private static bool ReadTime(IQueryCollection query, string name, DateTime? fallback, out DateTime? value)
    {
        value = fallback;
        if (!query.TryGetValue(name, out var text))
            return true;
        if (!DateTimeOffset.TryParseExact(text, UtcFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var parsed) || parsed.Offset != TimeSpan.Zero)
            return false;
        // PostgreSQL timestamptz uses microseconds. Both bounds compare against the next
        // representable instant when the client's precision is finer.
        var ticks = parsed.UtcDateTime.Ticks;
        var adjustment = (10 - ticks % 10) % 10;
        value = new DateTime(Math.Min(ticks + adjustment, DateTime.MaxValue.Ticks), DateTimeKind.Utc);
        return true;
    }
}