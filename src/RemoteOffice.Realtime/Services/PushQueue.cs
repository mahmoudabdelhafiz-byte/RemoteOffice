using System.Threading.Channels;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.Realtime.Services;

/// <summary>
/// Notifications waiting to be sent to people's browsers. Knocks and invitations drop them here and carry on; a
/// background service delivers them, so a slow push service never delays the office.
/// </summary>
public sealed class PushQueue
{
    private readonly Channel<(Guid UserId, PushMessage Message)> _channel =
        Channel.CreateBounded<(Guid, PushMessage)>(new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Notify(Guid userId, PushMessage message) => _channel.Writer.TryWrite((userId, message));

    public IAsyncEnumerable<(Guid UserId, PushMessage Message)> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
