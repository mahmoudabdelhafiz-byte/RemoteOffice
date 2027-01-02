using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Push;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

/// <summary>
/// Notifications: people get a system notification when someone knocks or invites them, even with the office in
/// the background or closed, through Web Push.
/// </summary>
public class PushTests
{
    private static object Subscription(string endpoint) => new { endpoint, keys = new { p256dh = "BPublicKeyOfTheBrowser", auth = "authsecret" } };

    private static async Task SubscribeAsync(Person p, string endpoint) =>
        Assert.Equal(HttpStatusCode.NoContent, (await p.Http.PostAsJsonAsync("/api/push/subscriptions", Subscription(endpoint))).StatusCode);

    [Fact]
    public async Task The_server_has_one_public_key_for_browsers()
    {
        using var f = new OfficeFactory();
        var a = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/push/key");
        var b = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/push/key");
        Assert.True(a.GetProperty("enabled").GetBoolean());
        Assert.Equal(87, a.Str("publicKey").Length); // a P-256 public key, base64url
        Assert.Equal(a.Str("publicKey"), b.Str("publicKey"));
    }

    [Fact]
    public async Task A_knock_sends_a_notification_to_the_person_knocked_only()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await SubscribeAsync(omar, "https://push.example/omar-laptop");
        await SubscribeAsync(omar, "https://push.example/omar-phone");
        await SubscribeAsync(sara, "https://push.example/sara");

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, "Quick question");

        var pushes = await f.Push.WaitForAsync(2);
        Assert.Equal(["https://push.example/omar-laptop", "https://push.example/omar-phone"], pushes.Select(p => p.Endpoint).Order().ToList());
        var payload = JsonDocument.Parse(pushes[0].Payload).RootElement;
        Assert.Equal("Sara Hassan is knocking", payload.Str("title"));
        Assert.Equal("Quick question", payload.Str("body"));
        Assert.Equal($"/?knock={knock.Id}", payload.Str("url"));
        Assert.Equal("accept", payload.GetProperty("actions")[0].Str("action"));
        Assert.DoesNotContain(f.Push.Sent, p => p.Endpoint.Contains("sara"));
    }

    [Fact]
    public async Task Subscribing_twice_keeps_one_and_unsubscribing_stops_notifications()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await SubscribeAsync(omar, "https://push.example/omar");
        await SubscribeAsync(omar, "https://push.example/omar");
        Assert.Equal(1, await f.WithDbAsync(db => db.PushSubscriptions.CountAsync()));

        var res = await omar.Http.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/push/subscriptions")
        {
            Content = JsonContent.Create(new { endpoint = "https://push.example/omar" }),
        });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        await Task.Delay(800);
        Assert.Empty(f.Push.Sent);

        Assert.Equal(HttpStatusCode.BadRequest, (await omar.Http.PostAsJsonAsync("/api/push/subscriptions", Subscription("http://insecure.example/x"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await omar.Http.PostAsJsonAsync("/api/push/subscriptions", new { endpoint = "https://push.example/y" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().PostAsJsonAsync("/api/push/subscriptions", Subscription("https://push.example/z"))).StatusCode);
    }

    [Fact]
    public async Task A_browser_that_is_gone_is_forgotten()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await SubscribeAsync(omar, "https://push.example/old-browser");
        f.Push.Gone.Add("https://push.example/old-browser");

        await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        await f.Push.WaitForAsync(1);
        for (var i = 0; i < 30 && await f.WithDbAsync(db => db.PushSubscriptions.CountAsync()) > 0; i++) await Task.Delay(100);
        Assert.Equal(0, await f.WithDbAsync(db => db.PushSubscriptions.CountAsync()));
    }

    [Fact]
    public async Task A_knock_held_by_a_closed_door_notifies_only_when_it_rings()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await SubscribeAsync(omar, "https://push.example/omar");
        await omar.InvokeAsync("SetStatus", PresenceStatus.Focus, 60);
        await sara.WaitForAsync("PresenceChanged", e => e.Id("userId") == omar.Id && e.Str("status") == "Focus");

        await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        await Task.Delay(800);
        Assert.Empty(f.Push.Sent);

        await omar.InvokeAsync("SetStatus", PresenceStatus.Available, null);
        var pushes = await f.Push.WaitForAsync(1, timeoutMs: 8000);
        Assert.Contains("is knocking", JsonDocument.Parse(pushes[0].Payload).RootElement.Str("title"));
    }

    [Fact]
    public async Task A_meeting_invitation_sends_a_notification()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await SubscribeAsync(omar, "https://push.example/omar");
        var room = await f.WithDbAsync(db => db.Rooms.FirstAsync(r => r.Type == RoomType.Meeting));

        await sara.InvokeAsync<GatheringStartedDto>("StartMeeting", room.Id, new[] { omar.Id }, "Berth plan review");

        var payload = JsonDocument.Parse((await f.Push.WaitForAsync(1))[0].Payload).RootElement;
        Assert.Equal("Sara Hassan invites you to a meeting", payload.Str("title"));
        Assert.Contains("Berth plan review", payload.Str("body"));
    }
}

/// <summary>Stands in for the browsers' push services: records what would be sent; endpoints in Gone answer "gone".</summary>
public sealed class FakePushSender : IPushSender
{
    public record SentPush(string Endpoint, string Payload, int TtlSeconds);

    public ConcurrentBag<SentPush> Sent { get; } = [];
    public ConcurrentBag<string> Gone { get; } = [];

    public Task<PushResult> SendAsync(PushTarget target, string payload, int ttlSeconds, PushKeys keys, CancellationToken ct)
    {
        Sent.Add(new SentPush(target.Endpoint, payload, ttlSeconds));
        return Task.FromResult(Gone.Contains(target.Endpoint) ? PushResult.Gone : PushResult.Sent);
    }

    public async Task<IReadOnlyList<SentPush>> WaitForAsync(int count, int timeoutMs = 5000)
    {
        for (var waited = 0; waited < timeoutMs; waited += 50)
        {
            if (Sent.Count >= count) return Sent.ToList();
            await Task.Delay(50);
        }
        throw new TimeoutException($"Expected {count} push(es), got {Sent.Count}");
    }
}
