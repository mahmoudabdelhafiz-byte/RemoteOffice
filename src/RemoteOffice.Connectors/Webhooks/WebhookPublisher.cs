using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Connectors.Webhooks;

public record WebhookEvent(string Name, Guid TenantId, object Data, DateTimeOffset OccurredAt);

public interface IWebhookPublisher
{
    /// <summary>Queues the event. Delivery happens in the background so callers never wait on a slow receiver.</summary>
    void Publish(string eventName, Guid tenantId, object data);
}

/// <summary>Lookup for subscriptions; implemented by the data layer.</summary>
public interface IWebhookSubscriptionSource
{
    Task<IReadOnlyList<WebhookSubscription>> GetActiveAsync(Guid tenantId, CancellationToken ct);
}

public sealed class WebhookPublisher : BackgroundService, IWebhookPublisher
{
    public const string HttpClientName = "webhooks";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Channel<WebhookEvent> _queue = Channel.CreateBounded<WebhookEvent>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly IHttpClientFactory _httpFactory;
    private readonly IServiceProviderAccessor _services;
    private readonly ILogger<WebhookPublisher> _logger;

    public WebhookPublisher(IHttpClientFactory httpFactory, IServiceProviderAccessor services, ILogger<WebhookPublisher> logger)
    {
        _httpFactory = httpFactory;
        _services = services;
        _logger = logger;
    }

    public void Publish(string eventName, Guid tenantId, object data) =>
        _queue.Writer.TryWrite(new WebhookEvent(eventName, tenantId, data, DateTimeOffset.UtcNow));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var evt in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var subscriptions = await _services.RunScopedAsync<IWebhookSubscriptionSource, IReadOnlyList<WebhookSubscription>>(
                    s => s.GetActiveAsync(evt.TenantId, stoppingToken));
                foreach (var sub in subscriptions.Where(s => s.Wants(evt.Name)))
                    await DeliverAsync(sub, evt, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Webhook dispatch failed for {Event}", evt.Name);
            }
        }
    }

    private async Task DeliverAsync(WebhookSubscription sub, WebhookEvent evt, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { id = Guid.NewGuid(), type = evt.Name, occurredAt = evt.OccurredAt, data = evt.Data }, Json);
        var client = _httpFactory.CreateClient(HttpClientName);

        // Three attempts with a short back-off. Receivers should treat the event id as idempotency key.
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, sub.Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(WebhookSignature.HeaderName, WebhookSignature.Sign(sub.Secret, body, DateTimeOffset.UtcNow));
            try
            {
                using var response = await client.SendAsync(request, ct);
                if (response.IsSuccessStatusCode) return;
                _logger.LogWarning("Webhook {Event} to {Url} returned {Status} (attempt {Attempt})", evt.Name, sub.Url, response.StatusCode, attempt);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Webhook {Event} to {Url} failed (attempt {Attempt})", evt.Name, sub.Url, attempt);
            }
            await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
        }
    }
}

/// <summary>Small helper so singletons can use scoped services (like the database) safely.</summary>
public interface IServiceProviderAccessor
{
    Task<TResult> RunScopedAsync<TService, TResult>(Func<TService, Task<TResult>> work) where TService : notnull;
}
