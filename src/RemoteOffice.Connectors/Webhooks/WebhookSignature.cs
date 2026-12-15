using System.Security.Cryptography;
using System.Text;

namespace RemoteOffice.Connectors.Webhooks;

/// <summary>
/// HMAC-SHA256 signatures for webhooks in both directions.
/// Header format: <c>t=&lt;unix seconds&gt;,v1=&lt;hex hmac of "t.body"&gt;</c>. The timestamp blocks replays.
/// </summary>
public static class WebhookSignature
{
    public const string HeaderName = "X-Unifyri-Office-Signature";
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static string Sign(string secret, string body, DateTimeOffset now)
    {
        var timestamp = now.ToUnixTimeSeconds();
        return $"t={timestamp},v1={Compute(secret, timestamp, body)}";
    }

    public static bool Verify(string secret, string body, string? header, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(header)) return false;

        long? timestamp = null;
        string? signature = null;
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("t=") && long.TryParse(part[2..], out var t)) timestamp = t;
            else if (part.StartsWith("v1=")) signature = part[3..];
        }
        if (timestamp is null || signature is null) return false;

        var age = now - DateTimeOffset.FromUnixTimeSeconds(timestamp.Value);
        if (age.Duration() > Tolerance) return false;

        var expected = Compute(secret, timestamp.Value, body);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }

    private static string Compute(string secret, long timestamp, string body)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
