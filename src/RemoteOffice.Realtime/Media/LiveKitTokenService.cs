using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RemoteOffice.Realtime.Media;

public class LiveKitOptions
{
    public const string Section = "LiveKit";

    /// <summary>WebSocket URL the browser connects to, e.g. wss://media.example.com.</summary>
    public string Url { get; set; } = "ws://localhost:7880";
    public string ApiKey { get; set; } = "devkey";
    public string ApiSecret { get; set; } = "";
    public int TokenMinutes { get; set; } = 360;
}

/// <summary>
/// Issues LiveKit access tokens (HS256 JWTs with a "video" grant).
/// Format: https://docs.livekit.io/home/get-started/authentication/
/// </summary>
public sealed class LiveKitTokenService(IOptions<LiveKitOptions> options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private readonly LiveKitOptions _options = options.Value;

    public string ServerUrl => _options.Url;

    public string CreateJoinToken(string roomName, Guid userId, string displayName, string? metadata = null)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiSecret) || _options.ApiSecret.Length < 32)
            throw new InvalidOperationException("LiveKit:ApiSecret must be set (at least 32 characters).");

        var now = clock.GetUtcNow();
        var payload = new Dictionary<string, object?>
        {
            ["iss"] = _options.ApiKey,
            ["sub"] = userId.ToString(),
            ["name"] = displayName,
            ["nbf"] = now.AddSeconds(-10).ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(_options.TokenMinutes).ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["metadata"] = metadata,
            ["video"] = new Dictionary<string, object>
            {
                ["room"] = roomName,
                ["roomJoin"] = true,
                ["canPublish"] = true,
                ["canSubscribe"] = true,
                ["canPublishData"] = true,
            },
        };

        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload, Json));
        var signature = Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.ApiSecret), Encoding.ASCII.GetBytes($"{header}.{body}")));
        return $"{header}.{body}.{signature}";
    }

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
