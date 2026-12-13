using System.Net;
using Microsoft.Extensions.Hosting;

namespace PropertyExpert.Tests.Database;

internal sealed class WebhookClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new Receiver(send));

    private sealed class Receiver(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    public static HttpResponseMessage Reply(HttpStatusCode code) => new(code);
}

internal sealed class WorkerLifetime : IHostApplicationLifetime
{
    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => CancellationToken.None;
    public CancellationToken ApplicationStopped => CancellationToken.None;
    public void StopApplication() { }
}

internal sealed class AdjustableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}