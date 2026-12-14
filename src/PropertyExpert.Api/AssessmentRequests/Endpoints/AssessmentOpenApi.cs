using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace PropertyExpert.Api.AssessmentRequests.Endpoints;

internal sealed class AssessmentOpenApi : IOpenApiDocumentTransformer
{
    private const string ApiKeyScheme = "CorporationApiKey";
    private const string Assessments = "/api/assessment-requests";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Info.Title = "PropertyExpert Assessment API";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = "X-Api-Key",
            Description = "Corporation API key. The Compose demo seeds demo-key-a and demo-key-b."
        };

        foreach (var (path, item) in document.Paths)
        {
            if (!path.StartsWith(Assessments, StringComparison.Ordinal) || item.Operations is not { } operations)
                continue;

            foreach (var operation in operations.Values)
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(ApiKeyScheme, document)] = []
                });
            }

            if (path == Assessments && operations.TryGetValue(HttpMethod.Get, out var list))
                DescribeListFilters(list);

            if ((path.EndsWith("/documents", StringComparison.Ordinal) ||
                 path.EndsWith("/transitions", StringComparison.Ordinal)) &&
                operations.TryGetValue(HttpMethod.Post, out var change))
                AddParameter(change, "If-Match", ParameterLocation.Header, JsonSchemaType.String,
                    "Use the latest ETag, including its quotation marks. Example: \"1\".", required: true);
        }

        return Task.CompletedTask;
    }

    private static void DescribeListFilters(OpenApiOperation list)
    {
        AddParameter(list, "status", ParameterLocation.Query, JsonSchemaType.String, "Current assessment status.");
        AddParameter(list, "route", ParameterLocation.Query, JsonSchemaType.String, "Current routing decision.");
        AddParameter(list, "countryCode", ParameterLocation.Query, JsonSchemaType.String, "Uppercase country code.");
        AddParameter(list, "createdFrom", ParameterLocation.Query, JsonSchemaType.String, "Inclusive UTC start.");
        AddParameter(list, "createdTo", ParameterLocation.Query, JsonSchemaType.String, "Exclusive UTC end.");
        AddParameter(list, "pageSize", ParameterLocation.Query, JsonSchemaType.Integer, "1 to 100. Default 50.");
        AddParameter(list, "cursor", ParameterLocation.Query, JsonSchemaType.String, "nextCursor from the preceding page.");
        AddParameter(list, "cursorTtlMinutes", ParameterLocation.Query, JsonSchemaType.Integer,
            "First page only. 1 to 120 minutes. Default 30.");
    }

    private static void AddParameter(OpenApiOperation operation, string name, ParameterLocation location,
        JsonSchemaType type, string description, bool required = false)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = name,
            In = location,
            Required = required,
            Description = description,
            Schema = new OpenApiSchema { Type = type }
        });
    }
}