using System.Net.Http.Json;
using Rebus.Handlers;

namespace PropertyExpert.Api.Notifications;

public sealed class WebhookHandler(DeliveryStore store, IHttpClientFactory clients, TimeProvider clock,
    IHostApplicationLifetime lifetime, ILogger<WebhookHandler> logger) : IHandleMessages<DeliverEvent>
{
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(45), TimeSpan.FromMinutes(2)];

    public async Task Handle(DeliverEvent message)
    {
        var ct = lifetime.ApplicationStopping;
        var delivery = await store.Claim(message.EventId, clock.GetUtcNow().UtcDateTime, ct);
        if (delivery is null)
            return;

        if (string.IsNullOrWhiteSpace(delivery.WebhookUrl))
        {
            await store.Finish(delivery, "NotApplicable", delivery.FailedAttempts, null, clock.GetUtcNow().UtcDateTime, ct);
            return;
        }

        string? failure;
        try
        {
            using var client = clients.CreateClient("webhooks");
            using var request = new HttpRequestMessage(HttpMethod.Post, delivery.WebhookUrl)
            {
                Content = JsonContent.Create(new { delivery.EventId, delivery.RequestId,
                    delivery.EventType, delivery.OccurredAtUtc })
            };
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            failure = response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode}";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            failure = "HTTP timeout";
        }
        catch (HttpRequestException exception)
        {
            failure = exception.HttpRequestError.ToString();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (failure is null)
        {
            await store.Finish(delivery, "Delivered", delivery.FailedAttempts, null, now, ct);
            return;
        }

        var failed = delivery.FailedAttempts + 1;
        var exhausted = failed > RetryDelays.Length;
        await store.Finish(delivery, exhausted ? "Failed" : "Pending", failed, failure,
            exhausted ? now : now + RetryDelays[failed - 1], ct);

        logger.LogWarning("Webhook {EventId} failed on attempt {Attempt}: {Failure}", delivery.EventId, failed, failure);
    }
}