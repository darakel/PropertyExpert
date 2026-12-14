namespace PropertyExpert.Api.AssessmentRequests.Endpoints;

public sealed record CreateAssessmentBody(string ExternalOrderId, string CountryCode, string Currency,
    decimal EstimatedDamageAmount, string DamageType, DateOnly IncidentDate,
    bool? IsEmergency = null, string[]? Documents = null);

public sealed record AddDocumentsBody(string[] Documents);
public sealed record TransitionBody(string Action);

public sealed record AssessmentResource(Guid Id, string ExternalOrderId, string CountryCode, string Status,
    string Route, string RoutingReason, string[] MissingDocuments, string[] Documents,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, string ETag);

public sealed record AssessmentPage(IEnumerable<AssessmentResource> Items, string? NextCursor);