using System.Text.Json;

namespace PropertyExpert.Api.Notifications;

internal static class DemoReceiver
{
    internal static async Task Run()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();
        var app = builder.Build();
        app.MapPost("/webhooks/{tenant}", (string tenant, JsonElement message, ILoggerFactory loggerFactory) =>
        {
            loggerFactory.CreateLogger("DemoReceiver").LogInformation(
                "Webhook received for tenant {Tenant}: {EventId}",
                tenant, message.GetProperty("eventId").GetGuid());
            return Results.NoContent();
        });
        await app.RunAsync();
    }
}