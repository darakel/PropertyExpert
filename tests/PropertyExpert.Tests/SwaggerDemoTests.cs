using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PropertyExpert.Tests;

public sealed class SwaggerDemoTests
{
    [Test]
    public async Task DashboardIsOptInAndServesBundledAssets()
    {
        using var root = new WebApplicationFactory<Program>();
        using var disabled = root.WithWebHostBuilder(builder => builder.UseSetting("Demo:EnableSwagger", "false"));
        using var enabled = root.WithWebHostBuilder(builder => builder.UseSetting("Demo:EnableSwagger", "true"));
        using var defaultClient = disabled.CreateClient();
        using var demoClient = enabled.CreateClient();

        using var absent = await defaultClient.GetAsync("/swagger/index.html");
        using var page = await demoClient.GetAsync("/swagger/index.html");
        using var bundle = await demoClient.GetAsync("/swagger/swagger-ui-bundle.js");
        using var initializer = await demoClient.GetAsync("/swagger/index.js");
        var markup = await initializer.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(absent.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(bundle.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(initializer.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(markup, Does.Contain("/openapi/v1.json"));
        });
    }

    [Test]
    public async Task ContractDescribesApiKeysConditionalChangesAndListFilters()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var specification = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = specification.GetProperty("paths");
        var list = paths.GetProperty("/api/assessment-requests").GetProperty("get");
        var transition = paths.GetProperty("/api/assessment-requests/{id}/transitions").GetProperty("post");
        var key = specification.GetProperty("components").GetProperty("securitySchemes").GetProperty("CorporationApiKey");
        Assert.Multiple(() =>
        {
            Assert.That(key.GetProperty("name").GetString(), Is.EqualTo("X-Api-Key"));
            Assert.That(key.GetProperty("type").GetString(), Is.EqualTo("apiKey"));
            Assert.That(list.GetProperty("security")[0].TryGetProperty("CorporationApiKey", out _), Is.True);
            Assert.That(ParameterNames(list), Does.Contain("cursorTtlMinutes"));
            Assert.That(ParameterNames(transition), Does.Contain("If-Match"));
        });
    }

    private static IEnumerable<string?> ParameterNames(JsonElement operation) =>
        operation.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString());
}