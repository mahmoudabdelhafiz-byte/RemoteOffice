using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RemoteOffice.Connectors.Abstractions;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Connectors.Unifyri;
using RemoteOffice.Connectors.Webhooks;

namespace RemoteOffice.Connectors;

public static class ConnectorsServiceCollectionExtensions
{
    public static IServiceCollection AddConnectors(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<UnifyriOptions>(config.GetSection(UnifyriOptions.Section));
        services.AddSingleton<IServiceProviderAccessor, ScopedRunner>();

        var unifyri = config.GetSection(UnifyriOptions.Section).Get<UnifyriOptions>() ?? new UnifyriOptions();
        if (unifyri.Enabled && !string.IsNullOrWhiteSpace(unifyri.BaseUrl))
        {
            services.AddHttpClient<IWorkConnector, UnifyriConnector>(client =>
            {
                client.BaseAddress = new Uri(unifyri.BaseUrl.EndsWith('/') ? unifyri.BaseUrl : unifyri.BaseUrl + "/");
                client.Timeout = TimeSpan.FromSeconds(5);
            });
        }
        else
        {
            services.AddSingleton<IWorkConnector, NullWorkConnector>();
        }

        // AI colleagues (ReachFits marketing employee): status polling and chat.
        services.AddHttpClient(ReachFitsAgentClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(25));
        services.AddSingleton<IAgentClient, ReachFitsAgentClient>();
        services.AddHttpClient(PaperclipClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<IPaperclipClient, PaperclipClient>();

        services.AddHttpClient(WebhookPublisher.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<WebhookPublisher>();
        services.AddSingleton<IWebhookPublisher>(sp => sp.GetRequiredService<WebhookPublisher>());
        services.AddHostedService(sp => sp.GetRequiredService<WebhookPublisher>());
        return services;
    }
}
