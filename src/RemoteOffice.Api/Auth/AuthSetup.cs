using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;

namespace RemoteOffice.Api.Auth;

public class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>OIDC issuer shared with Unifyri (e.g. a Keycloak realm URL). Empty = development tokens only.</summary>
    public string Authority { get; set; } = "";
    public string Audience { get; set; } = "unifyri-office";
    /// <summary>The web app's client id at the identity provider (a public client using the code flow with PKCE).</summary>
    public string ClientId { get; set; } = "unifyri-office";
    /// <summary>Scopes the web app asks for. offline_access lets it renew tokens without signing in again.</summary>
    public string Scope { get; set; } = "openid profile email offline_access";
    /// <summary>Allows POST /api/auth/dev-login (email only, no password). Never enable in production.</summary>
    public bool DevLoginEnabled { get; set; }
    /// <summary>HS256 key for development tokens. At least 32 characters.</summary>
    public string DevSigningKey { get; set; } = "";
    public string DevIssuer { get; set; } = "unifyri-office-dev";
}

public static class AuthPolicies
{
    public const string Admin = "admin";
    public const string PublicApi = "public-api";
}

public static class AuthSetup
{
    public static IServiceCollection AddOfficeAuth(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        services.Configure<AuthOptions>(config.GetSection(AuthOptions.Section));
        services.AddSingleton<DevTokenIssuer>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.MapInboundClaims = false;
                if (!string.IsNullOrWhiteSpace(options.Authority))
                {
                    jwt.Authority = options.Authority;
                    jwt.Audience = options.Audience;
                    jwt.RequireHttpsMetadata = options.Authority.StartsWith("https", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    if (options.DevSigningKey.Length < 32)
                        throw new InvalidOperationException("Set Auth:Authority (OIDC) or Auth:DevSigningKey (32+ characters).");
                    jwt.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = options.DevIssuer,
                        ValidAudience = options.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.DevSigningKey)),
                        ClockSkew = TimeSpan.FromMinutes(1),
                    };
                }

                jwt.Events = new JwtBearerEvents
                {
                    // Browsers can't set headers on WebSockets, so SignalR sends the token in the query string.
                    OnMessageReceived = ctx =>
                    {
                        var token = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                            ctx.Token = token;
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = MapOidcUserAsync,
                };
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKeyHandler.SchemeName, _ => { });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.Admin, p => p.RequireClaim(OfficeClaims.Admin, "true"))
            .AddPolicy(AuthPolicies.PublicApi, p => p
                .AddAuthenticationSchemes(ApiKeyHandler.SchemeName)
                .RequireClaim(OfficeClaims.ApiClient));
        return services;
    }

    /// <summary>
    /// Tokens from the shared identity provider carry the provider's own subject. Find the matching
    /// office member (by external id, then email) and add the office's own claims.
    /// </summary>
    private static async Task MapOidcUserAsync(TokenValidatedContext ctx)
    {
        var principal = ctx.Principal!;
        if (principal.HasClaim(c => c.Type == OfficeClaims.UserId)) return;

        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var subject = principal.FindFirst("sub")?.Value;
        var email = principal.FindFirst("email")?.Value;

        var user = await db.Users.FirstOrDefaultAsync(u => u.IsActive &&
            ((subject != null && u.ExternalId == subject) || (email != null && u.Email == email)));
        if (user is null)
        {
            ctx.Fail("This account is not a member of any office.");
            return;
        }
        ((ClaimsIdentity)principal.Identity!).AddClaims(OfficeClaimsFor(user));
    }

    public static IEnumerable<Claim> OfficeClaimsFor(User user) =>
    [
        new(OfficeClaims.UserId, user.Id.ToString()),
        new(OfficeClaims.TenantId, user.TenantId.ToString()),
        new(OfficeClaims.Admin, user.IsAdmin ? "true" : "false"),
        new("name", user.DisplayName),
    ];
}

/// <summary>Signs short-lived development tokens for the dev login.</summary>
public sealed class DevTokenIssuer(Microsoft.Extensions.Options.IOptions<AuthOptions> options, TimeProvider clock)
{
    public string Issue(User user)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var token = new JwtSecurityToken(
            issuer: o.DevIssuer,
            audience: o.Audience,
            claims: AuthSetup.OfficeClaimsFor(user),
            notBefore: now,
            expires: now.AddHours(12),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.DevSigningKey)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
