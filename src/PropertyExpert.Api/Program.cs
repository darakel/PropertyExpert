using Microsoft.OpenApi;
using Npgsql;
using PropertyExpert.Api.AssessmentRequests.Endpoints;
using PropertyExpert.Api.AssessmentRequests.Persistence;
using PropertyExpert.Api.Notifications;
using PropertyExpert.Api.Storage;

if (args is ["migrate"])
{
    Migrations.Apply(Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
        ?? throw new InvalidOperationException("The migration connection string is required."),
        seedDemo: Environment.GetEnvironmentVariable("PROPERTYEXPERT_SEED_DEMO") == "true");
    return;
}

if (args is ["worker"])
{
    await WorkerHost.Run();
    return;
}

if (args is ["receiver"])
{
    await DemoReceiver.Run();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services => NpgsqlDataSource.Create(
    services.GetRequiredService<IConfiguration>().GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("The PostgreSQL application connection string is required.")));
builder.Services.AddSingleton<TenantAccess>();
builder.Services.AddSingleton<AssessmentStore>();
builder.Services.AddSingleton<CursorCodec>();
builder.Services.AddOpenApi(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
    options.AddDocumentTransformer<AssessmentOpenApi>();
});
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        var problem = context.ProblemDetails;
        if (!problem.Extensions.ContainsKey("code"))
            problem.Extensions["code"] = $"http_{problem.Status}";
        problem.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;
    };
});

var app = builder.Build();
app.Use(async (context, next) =>
{
    var correlationId = context.TraceIdentifier;
    context.Response.Headers["X-Correlation-Id"] = correlationId;
    using var scope = app.Logger.BeginScope(new Dictionary<string, object>
    {
        ["CorrelationId"] = correlationId
    });
    try
    {
        await next(context);
    }
    finally
    {
        app.Logger.LogInformation("HTTP {Method} {Route} responded with {StatusCode}",
            context.Request.Method, context.GetEndpoint()?.DisplayName, context.Response.StatusCode);
    }
});
app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapHealthChecks("/health");
app.MapOpenApi();
if (app.Configuration.GetValue<bool>("Demo:EnableSwagger"))
{
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "PropertyExpert Assessment API"));
}
app.MapAssessments();
app.Run();

public partial class Program;