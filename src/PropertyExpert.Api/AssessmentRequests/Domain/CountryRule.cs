namespace PropertyExpert.Api.AssessmentRequests.Domain;

public sealed record CountryRule(string CountryCode, string Currency, decimal Threshold, string[] AlwaysExpert)
{
    public CountryRule() : this("", "", 0, []) { }
}