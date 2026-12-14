using Npgsql;
using Rebus.Config;
using Rebus.Retry;
using Rebus.Retry.Simple;

namespace PropertyExpert.Api.Notifications;

public static class WorkerHost
{
    public static async Task Run()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();
        var connectionString = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("The worker PostgreSQL connection string is required.");
        Configure(builder.Services, connectionString);
        await builder.Build().RunAsync();
    }

    public static void Configure(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<DeliveryStore>();
        services.AddHttpClient("webhooks", client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddRebus((config, provider) => config
            .Transport(transport => transport.UsePostgreSql(connectionString, "transport",
                "assessment-webhooks", schemaName: "messaging"))
            .Options(options =>
            {
                options.SetNumberOfWorkers(2);
                options.SetMaxParallelism(8);
                options.RetryStrategy(errorQueueName: "assessment-webhooks-error", maxDeliveryAttempts: 3);
                options.Decorate<IErrorHandler>(context => new DeadLetterObserver(context.Get<IErrorHandler>(),
                    provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<DeadLetterObserver>>()));
            }));
        services.AddRebusHandler<WebhookHandler>();
        services.AddHostedService<OutboxRelay>();
    }
}