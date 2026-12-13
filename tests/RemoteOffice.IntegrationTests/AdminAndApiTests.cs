using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

public class BrandingAndDecorTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static async Task<Guid> UploadAsync(Person who, byte[] bytes, string contentType)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", "logo.png");
        var res = await who.Http.PostAsync("/api/assets", form);
        if (!res.IsSuccessStatusCode) return Guid.Empty;
        return (await res.Content.ReadFromJsonAsync<AssetDto>(OfficeFactory.Json))!.Id;
    }

    [Fact]
    public async Task Only_admins_change_the_company_look_and_everyone_sees_it()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var logo = await UploadAsync(admin, TinyPng, "image/png");
        Assert.NotEqual(Guid.Empty, logo);

        var body = new { companyName = "Blue Harbour", officeName = "Jeddah floor", logoAssetId = logo, primaryColor = "#1d4e89", wallColor = "#1b2b40", backgroundColor = "#e6ecf2" };
        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.PutAsJsonAsync("/api/admin/branding", body)).StatusCode);

        var dark = await admin.Http.PutAsJsonAsync("/api/admin/branding", new { body.companyName, body.officeName, body.logoAssetId, body.primaryColor, body.wallColor, backgroundColor = "#333333" });
        Assert.Equal(HttpStatusCode.BadRequest, dark.StatusCode);

        Assert.True((await admin.Http.PutAsJsonAsync("/api/admin/branding", body)).IsSuccessStatusCode);
        var change = await sara.WaitForAsync("BrandingChanged");
        Assert.Equal("Blue Harbour", change.Str("companyName"));
        Assert.EndsWith(".png", change.Str("logoUrl"));

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Equal("Jeddah floor", office!.Name);
        Assert.Equal("#1d4e89", office.Branding.PrimaryColor);
    }

    [Fact]
    public async Task Uploads_must_really_be_images()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.LoginAsync("sara@demo.local");
        Assert.Equal(Guid.Empty, await UploadAsync(sara, Encoding.UTF8.GetBytes("<script>alert(1)</script>"), "image/png"));
        Assert.Equal(Guid.Empty, await UploadAsync(sara, TinyPng, "image/svg+xml"));
        Assert.NotEqual(Guid.Empty, await UploadAsync(sara, TinyPng, "image/png"));
    }

    [Fact]
    public async Task Decorating_is_checked_saved_and_shown_to_everyone()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var mine = office!.Rooms.First(r => r.OwnerUserId == sara.Id);
        var theirs = office.Rooms.First(r => r.OwnerUserId == omar.Id);
        var theme = new ThemeDto("#e6ece8", null, "carpet");

        DecorPlacementDto Shelf(string link) => new("library-shelf-tall", SlotType.Floor, 1, 0, "oak", null, null, link, "Favourite reads");

        var unsafeLink = await sara.Http.PutAsJsonAsync($"/api/rooms/{mine.Id}/decor", new SaveDecorRequest(theme, [Shelf("javascript:alert(1)")]), OfficeFactory.Json);
        Assert.Equal(HttpStatusCode.BadRequest, unsafeLink.StatusCode);

        var notMine = await sara.Http.PutAsJsonAsync($"/api/rooms/{theirs.Id}/decor", new SaveDecorRequest(theme, []), OfficeFactory.Json);
        Assert.Equal(HttpStatusCode.Forbidden, notMine.StatusCode);

        var ok = await sara.Http.PutAsJsonAsync($"/api/rooms/{mine.Id}/decor", new SaveDecorRequest(theme, [Shelf("https://example.com/book")]), OfficeFactory.Json);
        ok.EnsureSuccessStatusCode();
        await omar.WaitForAsync("RoomDecorChanged", e => e.Id("roomId") == mine.Id);

        var room = await omar.Http.GetFromJsonAsync<RoomDto>($"/api/rooms/{mine.Id}/decor", OfficeFactory.Json);
        Assert.Equal("carpet", room!.Theme.FloorType);
        Assert.Single(room.Decor);
    }
}

public class PublicApiAndWebhookTests
{
    [Fact]
    public async Task Public_api_needs_a_valid_key()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        var anonymous = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/presence")).StatusCode);

        anonymous.DefaultRequestHeaders.Add("X-Api-Key", "ro_wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/presence")).StatusCode);

        // A normal sign-in token isn't enough either.
        Assert.NotEqual(HttpStatusCode.OK, (await admin.Http.GetAsync("/api/v1/presence")).StatusCode);

        var created = await admin.Http.PostAsJsonAsync("/api/admin/api-clients", new { name = "Unifyri" });
        var key = (await created.Content.ReadFromJsonAsync<CreatedApiClientDto>(OfficeFactory.Json))!.ApiKey;
        var unifyri = f.CreateClient();
        unifyri.DefaultRequestHeaders.Add("X-Api-Key", key);
        var presence = await unifyri.GetFromJsonAsync<List<PublicPresenceDto>>("/api/v1/presence", OfficeFactory.Json);
        Assert.Contains(presence!, p => p.UserId == admin.Id && p.Status == PresenceStatus.Available);

        var stored = await f.WithDbAsync(db => db.ApiClients.SingleAsync());
        Assert.NotEqual(key, stored.KeyHash); // only the hash is stored
    }

    [Fact]
    public async Task Incoming_webhooks_need_a_valid_signature_and_sync_members()
    {
        using var f = new OfficeFactory();
        var tenantId = await f.WithDbAsync(db => db.Tenants.Select(t => t.Id).SingleAsync());
        var http = f.CreateClient();
        var body = """{"type":"user.created","data":{"id":"u-123","email":"Hana@Demo.local","name":"Hana Ali","timeZone":"Africa/Cairo"}}""";

        async Task<HttpResponseMessage> Send(string? signature)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/unifyri?tenant={tenantId}") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (signature is not null) req.Headers.Add(WebhookSignature.HeaderName, signature);
            return await http.SendAsync(req);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(WebhookSignature.Sign("wrong-secret", body, DateTimeOffset.UtcNow))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(WebhookSignature.Sign(OfficeFactory.WebhookSecret, body, DateTimeOffset.UtcNow))).StatusCode);

        var hana = await f.WithDbAsync(db => db.Users.SingleAsync(u => u.ExternalId == "u-123"));
        Assert.Equal("hana@demo.local", hana.Email);
        Assert.Equal("Africa/Cairo", hana.TimeZone);
    }
}

public class SecurityTests
{
    [Fact]
    public async Task Companies_cannot_see_or_reach_each_other()
    {
        using var f = new OfficeFactory();
        // A second company with one member and one room.
        var (otherUserId, otherRoomId) = await f.WithDbAsync(async db =>
        {
            var tenant = new Tenant { Name = "Other Co" };
            var office = new Office { TenantId = tenant.Id, Name = "Other office" };
            var user = new User { TenantId = tenant.Id, Email = "x@other.local", DisplayName = "Xena Other", WorkDays = WorkHours.EveryDay, WorkStart = new(0, 0), WorkEnd = new(23, 59) };
            var room = new Room { TenantId = tenant.Id, OfficeId = office.Id, Type = RoomType.Private, Name = "Xena's office", OwnerUserId = user.Id, LiveKitRoomName = "room-other" };
            db.AddRange(tenant, office, user, room);
            await db.SaveChangesAsync();
            return (user.Id, room.Id);
        });

        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var xena = await f.ConnectAsync("x@other.local");

        Assert.Equal(HttpStatusCode.NotFound, (await sara.Http.GetAsync($"/api/rooms/{otherRoomId}/decor")).StatusCode);
        var office = await xena.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Single(office!.Members);

        var knock = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<KnockDto>("Knock", otherUserId, null));
        Assert.Contains("isn't in your office", knock.Message);
        var dm = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<MessageDto>("SendMessage", ChannelType.Direct, otherUserId, "hi"));
        Assert.Contains("isn't in your office", dm.Message);

        // Presence changes in one company don't reach the other.
        await sara.InvokeAsync("SetStatus", PresenceStatus.Focus, 30);
        Assert.True(await xena.NeverGetsAsync("PresenceChanged", e => e.Id("userId") == sara.Id));
    }
}
