using System.Text.Json;

using PropertyExpert.Api.AssessmentRequests.Application;
using PropertyExpert.Api.AssessmentRequests.Domain;
using PropertyExpert.Api.AssessmentRequests.Persistence;

namespace PropertyExpert.Api.AssessmentRequests.Endpoints;

public static partial class AssessmentEndpoints
{
    private static Task<IResult> Transition(Guid id, HttpContext context, TenantAccess access,
        AssessmentStore store, TimeProvider clock) => Change(id, context, access, store, clock, ApplyTransition);

    private static Task<IResult> AddDocuments(Guid id, HttpContext context, TenantAccess access,
        AssessmentStore store, TimeProvider clock) => Change(id, context, access, store, clock, ApplyDocuments);

    private static async Task<IResult> Change(Guid id, HttpContext context, TenantAccess access,
        AssessmentStore store, TimeProvider clock, Func<AssessmentRequest, JsonElement, ChangeResult> apply)
    {
        var tenant = await Authorize(context, access);
        if (tenant is null)
            return Unauthorized();

        var order = await store.Get(tenant.Id, id, context.RequestAborted);
        if (order is null)
            return NotFound();

        var version = context.Request.Headers.IfMatch;
        if (version.Count == 0)
            return Problem(428, "if_match_required", "The current ETag is required.");
        if (version.Count != 1 || version[0] != order.ETag())
            return Stale();

        using var body = await ReadBody(context);
        if (body is null || body.RootElement.ValueKind != JsonValueKind.Object)
            return Invalid(new() { ["body"] = ["Expected a valid JSON object."] });

        var change = apply(order, body.RootElement);
        if (change.Error is not null)
            return change.Error;

        var updated = await store.Update(tenant.Id, order, change.Desired!, change.Trigger!,
            clock.GetUtcNow().UtcDateTime, context.RequestAborted);
        if (updated is null)
            return Stale();

        context.Response.Headers.ETag = updated.ETag();
        return Results.Ok(updated.Representation());
    }

    private static ChangeResult ApplyTransition(AssessmentRequest order, JsonElement body)
    {
        var action = SubmissionValidation.Text(body, "action");
        if (action is not ("Start" or "Complete" or "Cancel"))
            return new(Error: Invalid(new() { ["action"] = ["Expected Start, Complete or Cancel."] }));

        var status = (action, order.Status) switch
        {
            ("Start", "Open") => "InReview",
            ("Complete", "InReview") => "Completed",
            ("Cancel", "AwaitingDocuments" or "Open" or "InReview") => "Cancelled",
            _ => null
        };
        return status is null ? new(Error: InvalidStatus(order, action))
            : new(order with { Status = status }, action);
    }

    private static ChangeResult ApplyDocuments(AssessmentRequest order, JsonElement body)
    {
        var errors = new Dictionary<string, string[]>();
        var documents = SubmissionValidation.ReadDocuments(body, errors);
        if (documents.Length + order.Documents.Length > 20)
            errors["documents"] = ["The assessment may hold at most 20 document entries."];
        if (errors.Count != 0)
            return new(Error: Invalid(errors));
        if (order.Status is "Completed" or "Cancelled")
            return new(Error: InvalidStatus(order, "AddDocuments"));

        var combined = order.Documents.Concat(documents).ToArray();
        var desired = order with { Documents = combined };
        if (order.Status == "AwaitingDocuments")
        {
            var missing = AssessmentRouting.MissingDocuments(combined);
            desired = desired with { MissingDocuments = missing };
            if (missing.Length == 0)
                desired = desired with { Status = "Open", Route = "AutomaticReview", RoutingReason = "DocumentsCompleted" };
        }

        return new(desired, "AddDocuments");
    }

    private static IResult InvalidStatus(AssessmentRequest order, string trigger) => Results.Problem(
        statusCode: 409, title: $"The requested change is not allowed in {order.Status}.",
        extensions: new Dictionary<string, object?>
        {
            ["code"] = "invalid_status", ["currentStatus"] = order.Status, ["trigger"] = trigger
        });

    private static IResult Stale() => Problem(412, "etag_mismatch", "The assessment ETag is stale.");

    private sealed record ChangeResult(AssessmentRequest? Desired = null, string? Trigger = null, IResult? Error = null);
}