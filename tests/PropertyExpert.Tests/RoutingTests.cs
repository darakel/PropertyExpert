using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Tests;

public sealed class RoutingTests
{
    [TestCase(true, 10000, "Fire", 10000, "Emergency")]
    [TestCase(false, 10000, "Water", 10000, "DamagesAtOrAboveThreshold")]
    [TestCase(false, 5000, "Water", 5000, "DamagesAtOrAboveThreshold")]
    [TestCase(false, 4999, "Fire", 5000, "DamageTypeRequiresExpert")]
    [TestCase(false, 4999, "Water", 5000, "RequiredDocumentsPresent")]
    public void RulesRunInPriorityOrder(bool emergency, int amount, string damage, int threshold, string reason)
    {
        var input = new IntakeSubmission("order", "DE", "EUR", amount, damage,
            new DateOnly(2026, 12, 1), emergency, ["DamagePhoto", "CostEstimate"]);
        var decision = AssessmentRouting.Decide(input, new("DE", "EUR", threshold, ["Fire"]));
        Assert.Multiple(() =>
        {
            Assert.That(decision.Reason, Is.EqualTo(reason));
            Assert.That(decision.Route, Is.EqualTo(reason == "RequiredDocumentsPresent"
                ? "AutomaticReview" : "ExpertReview"));
            Assert.That(decision.InitialStatus, Is.EqualTo("Open"));
            Assert.That(decision.MissingDocuments, Is.Empty);
        });
    }

    [TestCase("", "DamagePhoto,InvoiceOrCostEstimate")]
    [TestCase("DamagePhoto", "InvoiceOrCostEstimate")]
    [TestCase("Invoice", "DamagePhoto")]
    public void ManualReviewListsMissingDocumentsInOrder(string supplied, string expected)
    {
        var input = new IntakeSubmission("order", "DE", "EUR", 100, "Water",
            new DateOnly(2026, 12, 1), false, supplied.Length == 0 ? [] : [supplied]);
        var decision = AssessmentRouting.Decide(input, new("DE", "EUR", 10000, ["Fire"]));
        Assert.Multiple(() =>
        {
            Assert.That(decision.Route, Is.EqualTo("ManualReview"));
            Assert.That(decision.InitialStatus, Is.EqualTo("AwaitingDocuments"));
            Assert.That(decision.MissingDocuments, Is.EqualTo(expected.Split(',')));
        });
    }
}