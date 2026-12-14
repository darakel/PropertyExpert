using System.Text.Json;
using PropertyExpert.Api.AssessmentRequests.Application;
using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Tests;

public sealed class SubmissionValidationTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);
    private static readonly Dictionary<string, CountryRule> Rules = new()
    {
        ["DE"] = new("DE", "EUR", 10000, [])
    };

    [TestCase("2023-12-12", false)]
    [TestCase("2023-12-13", true)]
    [TestCase("2026-12-13", true)]
    [TestCase("2026-12-14", false)]
    public void IncidentDateUsesInclusiveUtcBoundaries(string date, bool valid)
    {
        using var json = JsonDocument.Parse($$"""
            {"externalOrderId":" order ","countryCode":"DE","currency":"EUR",
             "estimatedDamageAmount":12.50,"damageType":"Water","incidentDate":"{{date}}"}
            """);
        var result = SubmissionValidation.Validate(json.RootElement, Rules, Today);
        Assert.That(result.Errors.ContainsKey("incidentDate"), Is.EqualTo(!valid));
        Assert.That(result.Submission is not null, Is.EqualTo(valid));
    }

    [Test]
    public void ReportsTypeAndBusinessErrorsTogether()
    {
        using var json = JsonDocument.Parse("""
            {"externalOrderId":" ","countryCode":"de","currency":22,
             "estimatedDamageAmount":"12","damageType":"fire","incidentDate":"tomorrow",
             "isEmergency":1,"documents":["photo",false]}
            """);
        var result = SubmissionValidation.Validate(json.RootElement, Rules, Today);
        Assert.That(result.Errors.Keys, Is.EquivalentTo(new[] { "externalOrderId", "countryCode", "currency",
            "estimatedDamageAmount", "damageType", "incidentDate", "isEmergency", "documents" }));
    }

    [TestCase("ORD\0-1")]
    [TestCase(" ")]
    public void UnpersistableExternalKeysReturnFieldErrors(string key)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { externalOrderId = key }));
        var result = SubmissionValidation.Validate(json.RootElement, Rules, Today);
        Assert.That(result.Errors.Keys, Does.Contain("externalOrderId"));
    }

    [Test]
    public void CanonicalFormIgnoresDocumentDuplicationOrderAndNumericScale()
    {
        var input = new IntakeSubmission("order", "DE", "EUR", 12.50m, "Water", Today, false,
            ["DamagePhoto", "Invoice", "Invoice"]);
        var equivalent = input with { Amount = 12.5m, Documents = ["Invoice", "DamagePhoto"] };
        Assert.That(input.CanonicalJson(), Is.EqualTo(equivalent.CanonicalJson()));
    }
}