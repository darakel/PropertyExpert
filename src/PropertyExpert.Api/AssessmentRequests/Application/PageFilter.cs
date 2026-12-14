namespace PropertyExpert.Api.AssessmentRequests.Application;

internal sealed record PageFilter(string? Status, string? Route, string? CountryCode, DateTime? CreatedFrom,
    DateTime? CreatedTo, int PageSize);

internal sealed record CursorPosition(Guid Id, DateTime CreatedAtUtc, string Snapshot);