namespace PropertyExpert.Api.AssessmentRequests.Domain;

public record AssessmentRequest(Guid Id, string ExternalOrderId, string CountryCode, string Status,
    string Route, string RoutingReason, string[] MissingDocuments, string[] Documents,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, long Version, string OriginalSubmission)
{
    public AssessmentRequest() : this(Guid.Empty, "", "", "", "", "", [], [], default, default, 0, "") { }
}