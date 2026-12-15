using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RemoteOffice.Connectors.Abstractions;

namespace RemoteOffice.Connectors.Unifyri;

public class UnifyriOptions
{
    public const string Section = "Connectors:Unifyri";

    public bool Enabled { get; set; }
    /// <summary>Base URL of the Unifyri API, e.g. https://app.unifyri.com/api/.</summary>
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    /// <summary>Shared secret used to verify webhooks coming from Unifyri.</summary>
    public string WebhookSecret { get; set; } = "";

    // Endpoint paths are configurable until the Unifyri public API is final.
    public string TasksPath { get; set; } = "v1/users/{userId}/tasks?status=open";
    public string CallLogPath { get; set; } = "v1/meetings/external";
    public string UsersPath { get; set; } = "v1/users";
}

/// <summary>Talks to Unifyri over its REST API.</summary>
public sealed class UnifyriConnector(HttpClient http, IOptions<UnifyriOptions> options, ILogger<UnifyriConnector> logger)
    : IWorkConnector
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly UnifyriOptions _options = options.Value;

    public string Name => "unifyri";

    public async Task<IReadOnlyList<WorkTask>> GetCurrentTasksAsync(string externalUserId, CancellationToken ct = default)
    {
        if (!_options.Enabled || string.IsNullOrEmpty(externalUserId)) return [];
        try
        {
            var path = _options.TasksPath.Replace("{userId}", Uri.EscapeDataString(externalUserId));
            using var request = NewRequest(HttpMethod.Get, path);
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var tasks = await response.Content.ReadFromJsonAsync<List<UnifyriTaskDto>>(Json, ct) ?? [];
            return tasks.Select(t => new WorkTask(t.Id, t.Title, t.Status, t.ProjectId, t.ProjectName, t.Url, t.DueDate)).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            // The office keeps working when Unifyri is slow or down; the panel just shows no tasks.
            logger.LogWarning(ex, "Could not load Unifyri tasks for {UserId}", externalUserId);
            return [];
        }
    }

    public async Task LinkCallAsync(CallSummary call, CancellationToken ct = default)
    {
        if (!_options.Enabled) return;
        using var request = NewRequest(HttpMethod.Post, _options.CallLogPath);
        request.Content = JsonContent.Create(new
        {
            source = "unifyri-office",
            externalId = call.CallId,
            projectId = call.ExternalProjectId,
            startedAt = call.StartedAt,
            endedAt = call.EndedAt,
            participants = call.ParticipantExternalIds,
        }, options: Json);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            logger.LogWarning("Unifyri rejected call log {CallId}: {Status}", call.CallId, response.StatusCode);
    }

    public async Task<IReadOnlyList<ConnectedUser>> SyncUsersAsync(CancellationToken ct = default)
    {
        if (!_options.Enabled) return [];
        using var request = NewRequest(HttpMethod.Get, _options.UsersPath);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var users = await response.Content.ReadFromJsonAsync<List<UnifyriUserDto>>(Json, ct) ?? [];
        return users.Select(u => new ConnectedUser(u.Id, u.Email, u.Name, u.AvatarUrl, u.Active)).ToList();
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        return request;
    }

    private sealed record UnifyriTaskDto(string Id, string Title, string? Status, string? ProjectId, string? ProjectName,
        string? Url, DateTimeOffset? DueDate);

    private sealed record UnifyriUserDto(string Id, string Email, string Name, string? AvatarUrl, bool Active = true);
}
