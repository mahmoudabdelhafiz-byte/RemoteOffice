using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.IntegrationTests;

/// <summary>What a real deployment needs: its first company and admin, adding people, and keys that survive redeploys.</summary>
public class DeploymentTests
{
    private static Dictionary<string, string?> RealCompany(string? keysPath = null) => new()
    {
        ["Seed:Demo"] = "false",
        ["Bootstrap:CompanyName"] = "Acme Logistics",
        ["Bootstrap:AdminEmail"] = "Owner@Acme.example",
        ["Bootstrap:AdminName"] = "Office Owner",
        ["Bootstrap:TimeZone"] = "Africa/Cairo",
        ["DataProtection:KeysPath"] = keysPath,
    };

    [Fact]
    public async Task The_first_start_creates_the_company_its_office_and_the_first_admin_once()
    {
        using var f = new OfficeFactory(RealCompany());
        await using var owner = await f.ConnectAsync("owner@acme.example");

        var office = await owner.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var me = Assert.Single(office!.Members);
        Assert.Equal(("Office Owner", true), (me.DisplayName, me.IsAdmin));
        Assert.Contains(office.Rooms, r => r.Type == RoomType.Private && r.OwnerUserId == me.Id && r.Name == "Office's office");
        Assert.Contains(office.Rooms, r => r.Type == RoomType.Meeting);
        Assert.Contains(office.Rooms, r => r.Type == RoomType.Lounge);

        var tenant = await f.WithDbAsync(db => db.Tenants.SingleAsync());
        Assert.Equal("Acme Logistics", tenant.Name);

        // Starting again (another factory on a fresh database would seed; here the same database restarts) changes nothing
        await DbInitializerRunsAgain(f);
        Assert.Equal(1, await f.WithDbAsync(db => db.Tenants.CountAsync()));
        Assert.Equal(1, await f.WithDbAsync(db => db.Users.CountAsync()));
    }

    private static Task DbInitializerRunsAgain(OfficeFactory f) =>
        f.WithDbAsync(async db =>
        {
            await RemoteOffice.Infrastructure.Persistence.DbInitializer.InitializeAsync(db, seedDemo: false,
                Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
                new RemoteOffice.Infrastructure.Persistence.FirstCompany("Acme Logistics", "owner@acme.example", "Office Owner", "Africa/Cairo"));
            return 0;
        });

    [Fact]
    public async Task An_admin_adds_a_person_and_they_get_an_office()
    {
        using var f = new OfficeFactory(RealCompany());
        await using var owner = await f.ConnectAsync("owner@acme.example");

        var res = await owner.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "Hana@Acme.example", name = "Hana Ali", title = "Planner", timeZone = "Asia/Riyadh" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var hana = await res.Content.ReadFromJsonAsync<JsonElement>();

        var office = await owner.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var member = office!.Members.Single(m => m.DisplayName == "Hana Ali");
        Assert.Equal(member.Id, hana.Id("id"));
        Assert.Equal("Planner", member.Title);
        Assert.Contains(office.Rooms, r => r.OwnerUserId == member.Id && r.Name == "Hana's office");

        await using var hanaSession = await f.ConnectAsync("hana@acme.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await hanaSession.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "x@acme.example", name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "hana@acme.example", name = "Hana again" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "not-an-email", name = "Bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "ok@acme.example", name = "Bad zone", timeZone = "Mars/Base" })).StatusCode);
    }

    [Fact]
    public async Task A_person_created_in_unifyri_gets_an_office_too()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        var tenantId = await f.WithDbAsync(db => db.Tenants.Select(t => t.Id).SingleAsync());
        var body = """{"type":"user.created","data":{"id":"u-900","email":"karim@demo.local","name":"Karim Nabil","timeZone":"Africa/Cairo"}}""";
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/unifyri?tenant={tenantId}") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add(WebhookSignature.HeaderName, WebhookSignature.Sign(OfficeFactory.WebhookSecret, body, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NoContent, (await f.CreateClient().SendAsync(req)).StatusCode);

        var office = await admin.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var karim = office!.Members.Single(m => m.DisplayName == "Karim Nabil");
        Assert.Single(office.Rooms, r => r.OwnerUserId == karim.Id);

        // An update doesn't add a second office
        var update = body.Replace("user.created", "user.updated").Replace("Karim Nabil", "Karim N.");
        var again = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/unifyri?tenant={tenantId}") { Content = new StringContent(update, Encoding.UTF8, "application/json") };
        again.Headers.Add(WebhookSignature.HeaderName, WebhookSignature.Sign(OfficeFactory.WebhookSecret, update, DateTimeOffset.UtcNow));
        await f.CreateClient().SendAsync(again);
        Assert.Equal(1, await f.WithDbAsync(db => db.Rooms.CountAsync(r => r.OwnerUserId == karim.Id)));
    }

    [Fact]
    public async Task Encryption_keys_are_saved_to_the_configured_folder_so_saved_agent_keys_survive_a_redeploy()
    {
        var keys = Path.Combine(Path.GetTempPath(), "ro-keys-" + Guid.NewGuid().ToString("N"));
        using (var f = new OfficeFactory(RealCompany(keys)))
        {
            await using var owner = await f.ConnectAsync("owner@acme.example");
            Assert.Equal(HttpStatusCode.OK, (await owner.Http.PutAsJsonAsync("/api/admin/paperclip",
                new { baseUrl = "https://paperclip.test", apiKey = "pcp_board_test", companyId = "co-1" })).StatusCode);
        }
        Assert.NotEmpty(Directory.GetFiles(keys, "*.xml"));
        Directory.Delete(keys, true);
    }

    [Fact]
    public async Task The_browser_learns_which_sign_in_this_server_uses()
    {
        using (var demo = new OfficeFactory())
        {
            var config = await demo.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");
            Assert.True(config.GetProperty("devLogin").GetBoolean());
            Assert.Equal(JsonValueKind.Null, config.GetProperty("authority").ValueKind);
        }

        using var real = new OfficeFactory(new Dictionary<string, string?>
        {
            ["Auth:DevLoginEnabled"] = "false",
            ["Auth:Authority"] = "https://id.acme.example/realms/acme",
            ["Auth:ClientId"] = "unifyri-office-web",
        });
        var oidc = await real.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");
        Assert.False(oidc.GetProperty("devLogin").GetBoolean());
        Assert.Equal("https://id.acme.example/realms/acme", oidc.Str("authority"));
        Assert.Equal("unifyri-office-web", oidc.Str("clientId"));
        Assert.Contains("openid", oidc.Str("scope"));
        // Email-only sign-in is refused when it's off
        Assert.Equal(HttpStatusCode.Forbidden, (await real.CreateClient().PostAsJsonAsync("/api/auth/dev-login", new { email = "sara@demo.local" })).StatusCode);
    }

    [Fact]
    public async Task With_the_identity_provider_set_up_the_test_email_sign_in_still_works_when_turned_on()
    {
        // The identity provider here doesn't exist: email sign-in must not depend on it.
        using var f = new OfficeFactory(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = "https://id.acme.example/realms/acme",
            ["Auth:DevLoginEnabled"] = "true",
        });
        var config = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");
        Assert.True(config.GetProperty("devLogin").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, config.GetProperty("authority").ValueKind);

        await using var sara = await f.ConnectAsync("Sara@Demo.Local");
        Assert.Equal(HttpStatusCode.OK, (await sara.Http.GetAsync("/api/office")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sara.Http.GetAsync("/api/me")).StatusCode);

        // A made-up token is still refused
        var stranger = f.CreateClient();
        stranger.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not.a.token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/office")).StatusCode);
    }

    [Fact]
    public async Task An_admin_removes_a_person_and_their_office_goes()
    {
        using var f = new OfficeFactory(RealCompany());
        await using var owner = await f.ConnectAsync("owner@acme.example");
        var hana = await (await owner.Http.PostAsJsonAsync("/api/admin/members", new { email = "hana@acme.example", name = "Hana Ali" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var hanaId = hana.Id("id");
        await using var hanaSession = await f.ConnectAsync("hana@acme.example");

        Assert.Equal(HttpStatusCode.Forbidden, (await hanaSession.Http.DeleteAsync($"/api/admin/members/{hanaId}")).StatusCode);
        var me = (await owner.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json))!.Members.Single(m => m.IsAdmin);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Http.DeleteAsync($"/api/admin/members/{me.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Http.DeleteAsync($"/api/admin/members/{hanaId}")).StatusCode);
        var office = await owner.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.DoesNotContain(office!.Members, m => m.Id == hanaId);
        Assert.DoesNotContain(office.Rooms, r => r.OwnerUserId == hanaId);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Http.DeleteAsync($"/api/admin/members/{hanaId}")).StatusCode);

        // The same email can be added again later
        Assert.Equal(HttpStatusCode.OK, (await owner.Http.PostAsJsonAsync("/api/admin/members",
            new { email = "hana@acme.example", name = "Hana Ali" })).StatusCode);
    }
}
