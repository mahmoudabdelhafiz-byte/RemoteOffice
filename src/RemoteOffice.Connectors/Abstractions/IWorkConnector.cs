namespace RemoteOffice.Connectors.Abstractions;

/// <summary>A task from the connected work tool, shown when someone knocks or during a call.</summary>
public record WorkTask(string Id, string Title, string? Status, string? ProjectId, string? ProjectName, string? Url, DateTimeOffset? DueAt);

public record ConnectedUser(string ExternalId, string Email, string DisplayName, string? AvatarUrl, bool IsActive);

public record CallSummary(Guid CallId, string? ExternalProjectId, DateTimeOffset StartedAt, DateTimeOffset EndedAt,
    IReadOnlyList<string> ParticipantExternalIds);

/// <summary>
/// Everything the office needs from a work tool. Unifyri is the first implementation;
/// Jira, ClickUp and others can implement the same interface later.
/// </summary>
public interface IWorkConnector
{
    string Name { get; }
    Task<IReadOnlyList<WorkTask>> GetCurrentTasksAsync(string externalUserId, CancellationToken ct = default);
    Task LinkCallAsync(CallSummary call, CancellationToken ct = default);
    Task<IReadOnlyList<ConnectedUser>> SyncUsersAsync(CancellationToken ct = default);
}

/// <summary>Used when a tenant has no work tool connected.</summary>
public sealed class NullWorkConnector : IWorkConnector
{
    public string Name => "none";
    public Task<IReadOnlyList<WorkTask>> GetCurrentTasksAsync(string externalUserId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WorkTask>>([]);
    public Task LinkCallAsync(CallSummary call, CancellationToken ct = default) => Task.CompletedTask;
    public Task<IReadOnlyList<ConnectedUser>> SyncUsersAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ConnectedUser>>([]);
}
