using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace RemoteOffice.IntegrationTests;

/// <summary>
/// People signed in to Unifyri open the office without signing in again: Unifyri's server gives the browser a
/// short-lived pass signed with a shared secret, and the office exchanges it for its own session.
/// </summary>
public class UnifyriSignInTests
{
    private const string Secret = "unifyri-launch-secret-for-tests-0123456789";

    private static Dictionary<string, string?> Launch(bool devLogin = false) => new()
    {
        ["Auth:DevLoginEnabled"] = devLogin ? "true" : "false",
        ["Auth:Unifyri:LaunchSecret"] = Secret,
        ["Auth:Unifyri:LoginUrl"] = "https://app.unifyri.example/office/open",
    };

    /// <summary>What Unifyri's server makes (see docs/UNIFYRI_INTEGRATION.md §7).</summary>
    private static string Pass(string? sub = "u-1", string? email = "sara@demo.local", string secret = Secret,
        string issuer = "unifyri", string audience = "unifyri-office", TimeSpan? lifetime = null, DateTime? issued = null,
        string? id = null)
    {
        var now = issued ?? DateTime.UtcNow;
        var claims = new List<Claim> { new("jti", id ?? Guid.NewGuid().ToString("N")) };
        if (sub is not null) claims.Add(new("sub", sub));
        if (email is not null) claims.Add(new("email", email));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + (lifetime ?? TimeSpan.FromMinutes(2)),
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), SecurityAlgorithms.HmacSha256),
        });
    }

    private static Task<HttpResponseMessage> Exchange(OfficeFactory f, string pass) =>
        f.CreateClient().PostAsJsonAsync("/api/auth/unifyri", new { token = pass });

    [Fact]
    public async Task A_unifyri_pass_opens_the_office_without_another_sign_in()
    {
        using var f = new OfficeFactory(Launch());
        var config = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");
        Assert.Equal("https://app.unifyri.example/office/open", config.Str("unifyriLoginUrl"));
        Assert.False(config.GetProperty("devLogin").GetBoolean());

        var res = await Exchange(f, Pass());
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var login = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Sara Hassan", login.GetProperty("user").Str("displayName"));

        // The office session works for the API (and the email sign-in stays off)
        var http = f.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Str("token"));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/office")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.CreateClient().PostAsJsonAsync("/api/auth/dev-login", new { email = "sara@demo.local" })).StatusCode);
    }

    [Fact]
    public async Task People_are_found_by_their_unifyri_id_first()
    {
        using var f = new OfficeFactory(Launch());
        await f.WithDbAsync(async db =>
        {
            var omar = await db.Users.FirstAsync(u => u.Email == "omar@demo.local");
            omar.ExternalId = "unifyri-omar";
            return await db.SaveChangesAsync();
        });
        // Email changed in Unifyri but the id still matches
        var res = await Exchange(f, Pass(sub: "unifyri-omar", email: "omar.new@demo.local"));
        Assert.Equal("omar@demo.local", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user").Str("email"));
    }

    [Fact]
    public async Task Bad_passes_are_refused()
    {
        using var f = new OfficeFactory(Launch());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, Pass(secret: "another-secret-that-is-long-enough-0123456789"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, Pass(issuer: "someone-else"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, Pass(audience: "another-app"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, Pass(issued: DateTime.UtcNow.AddMinutes(-10)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, Pass(lifetime: TimeSpan.FromHours(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, "not-a-pass")).StatusCode);

        // A pass works once only
        var once = Pass(id: "pass-1");
        Assert.Equal(HttpStatusCode.OK, (await Exchange(f, once)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Exchange(f, once)).StatusCode);

        // Someone who isn't in the office
        Assert.Equal(HttpStatusCode.NotFound, (await Exchange(f, Pass(sub: "u-404", email: "stranger@nowhere.example"))).StatusCode);
    }

    [Fact]
    public async Task Without_a_launch_secret_unifyri_passes_are_off()
    {
        using var f = new OfficeFactory();
        Assert.Equal(HttpStatusCode.Forbidden, (await Exchange(f, Pass())).StatusCode);
        var config = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");
        Assert.Equal(JsonValueKind.Null, config.GetProperty("unifyriLoginUrl").ValueKind);
    }
}
