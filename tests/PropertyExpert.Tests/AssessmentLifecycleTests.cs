using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Tests;

public sealed class AssessmentLifecycleTests
{
    [TestCase("Open", "Start", "InReview")]
    [TestCase("InReview", "Complete", "Completed")]
    [TestCase("AwaitingDocuments", "Cancel", "Cancelled")]
    [TestCase("Open", "Complete", null)]
    [TestCase("Completed", "Start", null)]
    public void TransitionDependsOnCurrentState(string current, string action, string? expected)
    {
        var request = new AssessmentRequest() with { Status = current };
        Assert.That(AssessmentLifecycle.Transition(request, action)?.Status, Is.EqualTo(expected));
    }

    [Test]
    public void LastRequiredDocumentOpensManualReview()
    {
        var request = new AssessmentRequest() with
        {
            Status = "AwaitingDocuments",
            Route = "ManualReview",
            Documents = ["DamagePhoto"]
        };

        var (updated, error) = AssessmentLifecycle.AddDocuments(request, ["Invoice"]);

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Null);
            Assert.That(updated?.Status, Is.EqualTo("Open"));
            Assert.That(updated?.Route, Is.EqualTo("AutomaticReview"));
            Assert.That(updated?.MissingDocuments, Is.Empty);
        });
    }

    [Test]
    public void LimitCountsDuplicatesAndTakesPrecedenceOverClosedStatus()
    {
        var request = new AssessmentRequest() with
        {
            Status = "Completed",
            Documents = Enumerable.Repeat("Invoice", 20).ToArray()
        };

        Assert.That(AssessmentLifecycle.AddDocuments(request, ["Invoice"]).Rejection,
            Is.EqualTo(DocumentAdditionRejection.LimitExceeded));
        Assert.That(AssessmentLifecycle.AddDocuments(request, []).Rejection,
            Is.EqualTo(DocumentAdditionRejection.InvalidStatus));
    }
}