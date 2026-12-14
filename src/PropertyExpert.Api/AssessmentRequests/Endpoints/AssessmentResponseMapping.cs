using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Endpoints;

internal static class AssessmentResponseMapping
{
    public static string ETag(this AssessmentRequest request) => $"\"{request.Version}\"";

    public static AssessmentResource Representation(this AssessmentRequest request) =>
        new(request.Id, request.ExternalOrderId, request.CountryCode, request.Status, request.Route,
            request.RoutingReason, request.MissingDocuments, request.Documents, request.CreatedAtUtc,
            request.UpdatedAtUtc, request.ETag());
}