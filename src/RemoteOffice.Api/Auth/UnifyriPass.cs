using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace RemoteOffice.Api.Auth;

/// <summary>Sign-in from Unifyri: people signed in there open the office without signing in again.</summary>
public class UnifyriSignInOptions
{
    /// <summary>Shared with Unifyri's server, which signs the passes (HS256). At least 32 characters. Empty = off.</summary>
    public string LaunchSecret { get; set; } = "";
    /// <summary>Unifyri's page that makes a pass and sends the browser back; the office's login screen links to it.</summary>
    public string LoginUrl { get; set; } = "";
    /// <summary>The pass's issuer ("iss").</summary>
    public string Issuer { get; set; } = "unifyri";
    /// <summary>Longest a pass may be valid (exp minus iat).</summary>
    public int MaxPassSeconds { get; set; } = 300;

    public bool Enabled => LaunchSecret.Length >= 32;
}

/// <summary>Who a valid pass is for: the Unifyri user id and email.</summary>
public record UnifyriPassHolder(string? UnifyriUserId, string? Email);

/// <summary>
/// Checks a pass from Unifyri: signed with the shared secret, meant for the office, short-lived, and used once.
/// See docs/UNIFYRI_INTEGRATION.md §7 for how Unifyri makes one.
/// </summary>
public sealed class UnifyriPassCheck(IOptions<AuthOptions> options, TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _used = new();

    public async Task<UnifyriPassHolder?> CheckAsync(string? pass)
    {
        var o = options.Value;
        if (!o.Unifyri.Enabled || string.IsNullOrWhiteSpace(pass) || pass.Length > 4000) return null;
        var now = clock.GetUtcNow();
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(pass, new TokenValidationParameters
        {
            ValidIssuer = o.Unifyri.Issuer,
            ValidAudience = o.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Unifyri.LaunchSecret)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            LifetimeValidator = (notBefore, expires, _, _) =>
                expires is { } exp && exp.ToUniversalTime() > now.UtcDateTime.AddSeconds(-30)
                && (notBefore is not { } nbf || nbf.ToUniversalTime() <= now.UtcDateTime.AddSeconds(30)),
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token) return null;

        // Short-lived only: a pass that was made to last long is refused even if it hasn't expired.
        var issued = token.IssuedAt == DateTime.MinValue ? token.ValidFrom : token.IssuedAt;
        if (issued == DateTime.MinValue || (token.ValidTo - issued).TotalSeconds > o.Unifyri.MaxPassSeconds) return null;

        // Used once: remember each pass id until it expires.
        var id = token.Id;
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var (key, until) in _used)
            if (until < now) _used.TryRemove(key, out _);
        if (!_used.TryAdd(id, new DateTimeOffset(token.ValidTo, TimeSpan.Zero).AddSeconds(60))) return null;

        var sub = token.TryGetPayloadValue<string>("sub", out var s) ? s : null;
        var email = token.TryGetPayloadValue<string>("email", out var e) ? e?.Trim().ToLowerInvariant() : null;
        return sub is null && email is null ? null : new UnifyriPassHolder(sub, email);
    }
}
