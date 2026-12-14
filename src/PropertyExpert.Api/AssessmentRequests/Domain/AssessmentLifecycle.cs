namespace PropertyExpert.Api.AssessmentRequests.Domain;

public enum DocumentAdditionRejection
{
    LimitExceeded,
    InvalidStatus
}

public static class AssessmentLifecycle
{
    public static AssessmentRequest? Transition(AssessmentRequest request, string action)
    {
        var next = (action, request.Status) switch
        {
            ("Start", "Open") => "InReview",
            ("Complete", "InReview") => "Completed",
            ("Cancel", "AwaitingDocuments" or "Open" or "InReview") => "Cancelled",
            _ => null
        };
        return next is null ? null : request with { Status = next };
    }

    public static (AssessmentRequest? Request, DocumentAdditionRejection? Rejection) AddDocuments(
        AssessmentRequest request, string[] documents)
    {
        if (documents.Length + request.Documents.Length > 20)
            return (null, DocumentAdditionRejection.LimitExceeded);
        if (request.Status is "Completed" or "Cancelled")
            return (null, DocumentAdditionRejection.InvalidStatus);

        var combined = request.Documents.Concat(documents).ToArray();
        var updated = request with { Documents = combined };
        if (request.Status != "AwaitingDocuments")
            return (updated, null);

        var missing = AssessmentRouting.MissingDocuments(combined);
        updated = updated with { MissingDocuments = missing };
        return missing.Length == 0
            ? (updated with { Status = "Open", Route = "AutomaticReview", RoutingReason = "DocumentsCompleted" }, null)
            : (updated, null);
    }
}