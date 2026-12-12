using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Api;

public sealed class WebhookSubscriptionSource(IOfficeStore store) : IWebhookSubscriptionSource
{
    public Task<IReadOnlyList<WebhookSubscription>> GetActiveAsync(Guid tenantId, CancellationToken ct) =>
        store.GetWebhooksAsync(tenantId, ct);
}
