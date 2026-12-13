using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PropertyExpert.Tests;

public sealed class HttpFoundationTests
{
    [Test]
    public async Task HealthAndOpenApiAreAvailable()
    {
        using var application = new WebApplicationFactory<Program>();
        using var client = application.CreateClient();

        using var health = await client.GetAsync("/health");
        using var openApi = await client.GetAsync("/openapi/v1.json");

        Assert.Multiple(() =>
        {
            Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(openApi.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task UnmatchedPathUsesProblemDetailsAndRequestCorrelation()
    {
        using var application = new WebApplicationFactory<Program>();
        using var client = application.CreateClient();

        using var response = await client.GetAsync("/unknown");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem.GetProperty("code").GetString(), Is.EqualTo("http_404"));
            Assert.That(problem.GetProperty("correlationId").GetString(),
                Is.EqualTo(response.Headers.GetValues("X-Correlation-Id").Single()));
        });
    }
}