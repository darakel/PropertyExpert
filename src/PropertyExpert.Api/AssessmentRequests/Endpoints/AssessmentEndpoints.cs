using System.Text.Json;

using PropertyExpert.Api.AssessmentRequests.Application;
using PropertyExpert.Api.AssessmentRequests.Domain;
using PropertyExpert.Api.AssessmentRequests.Persistence;

namespace PropertyExpert.Api.AssessmentRequests.Endpoints;

public static partial class AssessmentEndpoints
{
    private const string BasePath = "/api/assessment-requests";

    public static void MapAssessments(this WebApplication app)
    {
        app.MapGet(BasePath, List).WithName("ListAssessments")
            .WithDescription("Filters: status, route, countryCode, createdFrom (inclusive UTC), createdTo (exclusive UTC), pageSize (1–100, default 50), cursor, cursorTtlMinutes (first page only, 1–120, default 30).")
            .Produces<AssessmentPage>().ProducesProblem(400).ProducesProblem(401);
        app.MapPost(BasePath, Submit).WithName("CreateAssessment")
            .Accepts<CreateAssessmentBody>("application/json")
            .Produces<AssessmentResource>(201).Produces<AssessmentResource>()
            .ProducesValidationProblem().ProducesProblem(401).ProducesProblem(409);
        app.MapGet(BasePath + "/{id:guid}", Get).WithName("GetAssessment")
            .Produces<AssessmentResource>().ProducesProblem(401).ProducesProblem(404);
        app.MapGet(BasePath + "/{id:guid}/history", History).WithName("GetAssessmentHistory")
            .Produces<IEnumerable<AuditEntry>>().ProducesProblem(401).ProducesProblem(404);
        DescribeChange<TransitionBody>(app.MapPost(BasePath + "/{id:guid}/transitions", Transition)
            .WithName("TransitionAssessment"));
        DescribeChange<AddDocumentsBody>(app.MapPost(BasePath + "/{id:guid}/documents", AddDocuments)
            .WithName("AddAssessmentDocuments"));
    }

    private static void DescribeChange<T>(RouteHandlerBuilder endpoint) where T : notnull => endpoint
        .Accepts<T>("application/json").WithDescription("Send the current ETag in If-Match.")
        .Produces<AssessmentResource>().ProducesValidationProblem()
        .ProducesProblem(401).ProducesProblem(404).ProducesProblem(409)
        .ProducesProblem(412).ProducesProblem(428);

    private static async Task<IResult> Submit(HttpContext context, TenantAccess access,
        AssessmentStore store, TimeProvider clock)
    {
        var tenant = await Authorize(context, access);
        if (tenant is null)
            return Unauthorized();

        using var body = await ReadBody(context);
        if (body is null)
            return Invalid(new() { ["body"] = ["Malformed JSON."] });

        var rules = await access.Rules(tenant, context.RequestAborted);
        var now = clock.GetUtcNow().UtcDateTime;
        var (input, errors) = SubmissionValidation.Validate(body.RootElement, rules, DateOnly.FromDateTime(now));
        if (input is null)
            return Invalid(errors);

        var routing = AssessmentRouting.Decide(input, rules[input.CountryCode]);
        var (order, created) = await store.Create(tenant.Id, input, routing, now, context.RequestAborted);

        if (!created && !string.Equals(input.CanonicalJson(), order.OriginalSubmission, StringComparison.Ordinal))
            return Results.Problem(statusCode: 409, title: "This external order has different submitted data.",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "external_order_conflict",
                    ["externalOrderId"] = input.ExternalOrderId
                });

        context.Response.Headers.ETag = order.ETag();
        return created ? Results.Created($"{BasePath}/{order.Id}", order.Representation())
            : Results.Ok(order.Representation());
    }

    private static async Task<IResult> Get(Guid id, HttpContext context, TenantAccess access, AssessmentStore store)
    {
        var tenant = await Authorize(context, access);
        if (tenant is null)
            return Unauthorized();

        var order = await store.Get(tenant.Id, id, context.RequestAborted);
        if (order is null)
            return NotFound();

        context.Response.Headers.ETag = order.ETag();
        return Results.Ok(order.Representation());
    }

    private static async Task<IResult> History(Guid id, HttpContext context, TenantAccess access, AssessmentStore store)
    {
        var tenant = await Authorize(context, access);
        if (tenant is null)
            return Unauthorized();

        var order = await store.Get(tenant.Id, id, context.RequestAborted);
        return order is null ? NotFound() : Results.Ok(await store.History(tenant.Id, id, context.RequestAborted));
    }

    private static Task<Tenant?> Authorize(HttpContext context, TenantAccess access)
    {
        var keys = context.Request.Headers["X-Api-Key"];
        return access.Resolve(keys.Count == 1 ? keys[0] : null, context.RequestAborted);
    }

    private static async Task<JsonDocument?> ReadBody(HttpContext context)
    {
        try
        {
            return await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IResult NotFound() => Problem(404, "assessment_not_found", "Assessment request not found.");
    private static IResult Unauthorized() => Problem(401, "invalid_api_key", "A valid API key is required.");

    private static IResult Problem(int status, string code, string title) =>
        Results.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static IResult Invalid(Dictionary<string, string[]> errors) =>
        Results.ValidationProblem(errors, statusCode: 400,
            extensions: new Dictionary<string, object?> { ["code"] = "invalid_request" });
}