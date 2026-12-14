namespace PropertyExpert.Api.AssessmentRequests.Domain;

public sealed record RoutingDecision(string Route, string Reason, string[] MissingDocuments)
{
    public string InitialStatus => Route == "ManualReview" ? "AwaitingDocuments" : "Open";
}

public static class AssessmentRouting
{
    public static RoutingDecision Decide(IntakeSubmission input, CountryRule rule)
    {
        if (input.IsEmergency)
            return new("ExpertReview", "Emergency", []);
        if (input.Amount >= rule.Threshold)
            return new("ExpertReview", "DamagesAtOrAboveThreshold", []);
        if (rule.AlwaysExpert.Contains(input.DamageType))
            return new("ExpertReview", "DamageTypeRequiresExpert", []);

        var missing = MissingDocuments(input.Documents);
        return missing.Length == 0
            ? new("AutomaticReview", "RequiredDocumentsPresent", [])
            : new("ManualReview", "RequiredDocumentsMissing", missing);
    }

    public static string[] MissingDocuments(string[] documents)
    {
        var missing = new List<string>(2);
        if (!documents.Contains("DamagePhoto"))
            missing.Add("DamagePhoto");
        if (!documents.Contains("Invoice") && !documents.Contains("CostEstimate"))
            missing.Add("InvoiceOrCostEstimate");
        return [.. missing];
    }
}