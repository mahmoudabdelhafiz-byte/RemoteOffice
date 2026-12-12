namespace RemoteOffice.Realtime.Presence;

/// <summary>Who is inside which shared room (meeting rooms and the lounge call).</summary>
public interface IRoomOccupancy
{
    /// <summary>Moves the user into the room. Returns the rooms whose occupancy changed.</summary>
    IReadOnlyList<Guid> Enter(Guid roomId, Guid userId);
    /// <summary>Removes the user from whatever room they are in. Returns the room they left, if any.</summary>
    Guid? Leave(Guid userId);
    Guid? RoomOf(Guid userId);
    IReadOnlyList<Guid> Occupants(Guid roomId);
    IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> All();
}

public sealed class InMemoryRoomOccupancy : IRoomOccupancy
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, HashSet<Guid>> _rooms = new();
    private readonly Dictionary<Guid, Guid> _userRoom = new();

    public IReadOnlyList<Guid> Enter(Guid roomId, Guid userId)
    {
        lock (_gate)
        {
            var changed = new List<Guid>();
            if (_userRoom.TryGetValue(userId, out var previous))
            {
                if (previous == roomId) return changed;
                RemoveUnsafe(previous, userId);
                changed.Add(previous);
            }
            if (!_rooms.TryGetValue(roomId, out var set)) _rooms[roomId] = set = new HashSet<Guid>();
            set.Add(userId);
            _userRoom[userId] = roomId;
            changed.Add(roomId);
            return changed;
        }
    }

    public Guid? Leave(Guid userId)
    {
        lock (_gate)
        {
            if (!_userRoom.Remove(userId, out var roomId)) return null;
            RemoveUnsafe(roomId, userId);
            return roomId;
        }
    }

    public Guid? RoomOf(Guid userId)
    {
        lock (_gate) return _userRoom.TryGetValue(userId, out var r) ? r : null;
    }

    public IReadOnlyList<Guid> Occupants(Guid roomId)
    {
        lock (_gate) return _rooms.TryGetValue(roomId, out var s) ? s.ToList() : [];
    }

    public IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> All()
    {
        lock (_gate) return _rooms.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Guid>)kv.Value.ToList());
    }

    private void RemoveUnsafe(Guid roomId, Guid userId)
    {
        if (!_rooms.TryGetValue(roomId, out var set)) return;
        set.Remove(userId);
        if (set.Count == 0) _rooms.Remove(roomId);
    }
}
