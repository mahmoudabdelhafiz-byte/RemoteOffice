using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime.Services;
using WebPush;

namespace RemoteOffice.Api.Push;

/// <summary>Where a notification goes: one browser's push address and keys.</summary>
public record PushTarget(string Endpoint, string P256dh, string Auth);

/// <summary>The server's Web Push (VAPID) keys and contact, which push services require.</summary>
public record PushKeys(string PublicKey, string PrivateKey, string Subject);

public enum PushResult { Sent, Gone, Failed }

/// <summary>Sends one notification to one browser's push service.</summary>
public interface IPushSender
{
    Task<PushResult> SendAsync(PushTarget target, string payload, int ttlSeconds, PushKeys keys, CancellationToken ct);
}

public sealed class WebPushSender(ILogger<WebPushSender> logger) : IPushSender
{
    private readonly WebPushClient _client = new();

    public async Task<PushResult> SendAsync(PushTarget target, string payload, int ttlSeconds, PushKeys keys, CancellationToken ct)
    {
        try
        {
            await _client.SendNotificationAsync(new WebPush.PushSubscription(target.Endpoint, target.P256dh, target.Auth), payload,
                new Dictionary<string, object>
                {
                    ["vapidDetails"] = new VapidDetails(keys.Subject, keys.PublicKey, keys.PrivateKey),
                    ["TTL"] = ttlSeconds,
                }, ct);
            return PushResult.Sent;
        }
        catch (WebPushException ex) when ((int)ex.StatusCode is 404 or 410)
        {
            return PushResult.Gone;
        }
        catch (Exception ex) when (ex is WebPushException or HttpRequestException or TaskCanceledException or ArgumentException)
        {
            logger.LogInformation("Push to {Host} failed: {Message}", new Uri(target.Endpoint).Host, ex.Message);
            return PushResult.Failed;
        }
    }
}

/// <summary>
/// The server's Web Push keys: from settings (Push:PublicKey, Push:PrivateKey) if given, otherwise made on first use
/// and kept in the database (private key encrypted), so every browser's subscription stays valid across restarts.
/// </summary>
public sealed class PushKeyStore(IServiceScopeFactory scopes, IConfiguration config, IDataProtectionProvider protection)
{
    private const string Name = "webpush-vapid";
    private readonly IDataProtector _protector = protection.CreateProtector("RemoteOffice.PushKeys");
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PushKeys? _keys;

    public async Task<PushKeys> GetAsync(CancellationToken ct = default)
    {
        if (_keys is not null) return _keys;
        await _gate.WaitAsync(ct);
        try
        {
            return _keys ??= await LoadOrCreateAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private string Subject()
    {
        if (config["Push:Subject"] is { Length: > 0 } s) return s;
        var site = config["Cors:Origins:0"];
        return site is not null && site.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? site : "mailto:office@localhost.invalid";
    }

    private async Task<PushKeys> LoadOrCreateAsync(CancellationToken ct)
    {
        if (config["Push:PublicKey"] is { Length: > 0 } pub && config["Push:PrivateKey"] is { Length: > 0 } priv)
            return new PushKeys(pub, priv, Subject());

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.ServerSecrets.FirstOrDefaultAsync(x => x.Name == Name, ct);
        if (saved is not null)
        {
            var pair = JsonSerializer.Deserialize<string[]>(_protector.Unprotect(saved.ValueProtected))!;
            return new PushKeys(pair[0], pair[1], Subject());
        }
        var made = VapidHelper.GenerateVapidKeys();
        db.ServerSecrets.Add(new ServerSecret
        {
            Name = Name,
            ValueProtected = _protector.Protect(JsonSerializer.Serialize(new[] { made.PublicKey, made.PrivateKey })),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        return new PushKeys(made.PublicKey, made.PrivateKey, Subject());
    }
}

/// <summary>Delivers queued notifications to every browser a person subscribed, and forgets browsers that are gone.</summary>
public sealed class PushDeliveryService(PushQueue queue, IServiceScopeFactory scopes, PushKeyStore keyStore, IPushSender sender,
    ILogger<PushDeliveryService> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (userId, message) in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var targets = await db.PushSubscriptions.Where(s => s.UserId == userId).ToListAsync(stoppingToken);
                if (targets.Count == 0) continue;
                var keys = await keyStore.GetAsync(stoppingToken);
                var payload = JsonSerializer.Serialize(new
                {
                    title = message.Title,
                    body = message.Body,
                    tag = message.Tag,
                    url = message.Url,
                    actions = message.Actions.Select(a => new { action = a.Action, title = a.Title }),
                    requireInteraction = message.RequireInteraction,
                }, Json);
                var results = await Task.WhenAll(targets.Select(t =>
                    sender.SendAsync(new PushTarget(t.Endpoint, t.P256dh, t.Auth), payload, message.TtlSeconds, keys, stoppingToken)));
                var gone = targets.Where((_, i) => results[i] == PushResult.Gone).ToList();
                if (gone.Count > 0)
                {
                    db.PushSubscriptions.RemoveRange(gone);
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sending a notification failed");
            }
        }
    }
}
