using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemoteOffice.Connectors.Agents;

public record AgentNeeds(int Drafts, int Replies, int FollowUps)
{
    public int Total => Drafts + Replies + FollowUps;
}

/// <summary>What an AI colleague is doing. State: off, working, waiting_for_you or idle.</summary>
public record AgentStatus(string Name, string Title, string State, string Activity, AgentNeeds NeedsYou);

public record AgentChatReply(string Reply, AgentStatus? Status);

public sealed class AgentUnavailableException(string reason) : Exception($"The AI colleague couldn't be reached ({reason}).")
{
    public string Reason { get; } = reason;
}

/// <summary>Talks to the service behind an AI colleague (ReachFits' marketing employee office API).</summary>
public interface IAgentClient
{
    Task<AgentStatus> GetStatusAsync(string baseUrl, string apiKey, CancellationToken ct);
    Task<AgentChatReply> ChatAsync(string baseUrl, string apiKey, string message, string? asker, CancellationToken ct);
}

/// <summary>ReachFits: GET /api/v1/employee/office/status and POST /api/v1/employee/office/chat with X-Api-Key.</summary>
public sealed class ReachFitsAgentClient(IHttpClientFactory factory) : IAgentClient
{
    public const string HttpClientName = "agents";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record StatusWire(string? Name, string? Title, string? State, string? Activity,
        [property: JsonPropertyName("needs_you")] NeedsWire? NeedsYou);

    private sealed record NeedsWire(int Drafts, int Replies, [property: JsonPropertyName("follow_ups")] int FollowUps);

    private sealed record ChatWire(string? Reply, StatusWire? Status);

    public async Task<AgentStatus> GetStatusAsync(string baseUrl, string apiKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(baseUrl, "status"));
        var wire = await SendAsync<StatusWire>(request, apiKey, ct);
        return ToStatus(wire);
    }

    public async Task<AgentChatReply> ChatAsync(string baseUrl, string apiKey, string message, string? asker, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(baseUrl, "chat"))
        {
            Content = JsonContent.Create(new { message, asker }),
        };
        var wire = await SendAsync<ChatWire>(request, apiKey, ct);
        if (string.IsNullOrWhiteSpace(wire.Reply)) throw new AgentUnavailableException("empty_reply");
        return new AgentChatReply(wire.Reply, wire.Status is null ? null : ToStatus(wire.Status));
    }

    private static Uri Url(string baseUrl, string path) => new($"{baseUrl.TrimEnd('/')}/api/v1/employee/office/{path}");

    private async Task<T> SendAsync<T>(HttpRequestMessage request, string apiKey, CancellationToken ct)
    {
        request.Headers.Add("X-Api-Key", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage response;
        try
        {
            response = await factory.CreateClient(HttpClientName).SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AgentUnavailableException(ex is TaskCanceledException ? "timeout" : "unreachable");
        }
        using (response)
        {
            if ((int)response.StatusCode is 401 or 403) throw new AgentUnavailableException("unauthorized");
            if (!response.IsSuccessStatusCode) throw new AgentUnavailableException($"http_{(int)response.StatusCode}");
            try
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new AgentUnavailableException("empty");
            }
            catch (JsonException)
            {
                throw new AgentUnavailableException("bad_response");
            }
        }
    }

    private static AgentStatus ToStatus(StatusWire w) => new(
        Trim(w.Name, 80) ?? "AI colleague",
        Trim(w.Title, 120) ?? "",
        Trim(w.State, 32) ?? "off",
        Trim(w.Activity, 300) ?? "",
        new AgentNeeds(w.NeedsYou?.Drafts ?? 0, w.NeedsYou?.Replies ?? 0, w.NeedsYou?.FollowUps ?? 0));

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];
}
