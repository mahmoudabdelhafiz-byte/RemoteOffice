using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.UnitTests;

public class PresenceTrackerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private readonly InMemoryPresenceTracker _tracker = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();

    [Fact]
    public void Connecting_makes_member_available_and_last_disconnect_makes_offline()
    {
        Assert.Equal(PresenceStatus.Available, _tracker.Connect(_tenant, _user, "c1", Now)!.Status);
        Assert.Null(_tracker.Connect(_tenant, _user, "c2", Now)); // second tab: no change
        Assert.Null(_tracker.Disconnect(_user, "c1", Now));
        Assert.Equal(PresenceStatus.Offline, _tracker.Disconnect(_user, "c2", Now)!.Status);
    }

    [Fact]
    public void Focus_ends_when_its_time_is_up()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        _tracker.SetStatus(_user, PresenceStatus.Focus, Now.AddMinutes(30), Now);
        Assert.Equal(PresenceStatus.Focus, _tracker.GetStatus(_user));

        Assert.Empty(_tracker.Sweep(Now.AddMinutes(29), TimeSpan.FromHours(1)));
        var change = Assert.Single(_tracker.Sweep(Now.AddMinutes(30), TimeSpan.FromHours(1)));
        Assert.Equal(PresenceStatus.Available, change.Status);
    }

    [Fact]
    public void Idle_member_goes_away_and_comes_back_on_activity()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        var change = Assert.Single(_tracker.Sweep(Now.AddMinutes(10), TimeSpan.FromMinutes(10)));
        Assert.Equal(PresenceStatus.Away, change.Status);

        Assert.Equal(PresenceStatus.Available, _tracker.Activity(_user, Now.AddMinutes(11))!.Status);
    }

    [Fact]
    public void Manual_away_is_not_cleared_by_activity()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        _tracker.SetStatus(_user, PresenceStatus.Away, null, Now);
        Assert.Null(_tracker.Activity(_user, Now.AddMinutes(1)));
        Assert.Equal(PresenceStatus.Away, _tracker.GetStatus(_user));
    }

    [Fact]
    public void Calls_show_as_in_meeting_and_restore_previous_status()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        _tracker.SetStatus(_user, PresenceStatus.Focus, null, Now);
        Assert.Equal(PresenceStatus.InMeeting, _tracker.SetInCall(_user, true)!.Status);
        Assert.Equal(PresenceStatus.Focus, _tracker.SetInCall(_user, false)!.Status);
    }

    [Fact]
    public void Only_available_focus_and_away_can_be_set_by_hand()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        Assert.Throws<DomainException>(() => _tracker.SetStatus(_user, PresenceStatus.InMeeting, null, Now));
        Assert.Throws<DomainException>(() => _tracker.SetStatus(_user, PresenceStatus.Focus, Now.AddMinutes(-1), Now));
    }

    [Fact]
    public void Snapshot_only_includes_the_tenant()
    {
        _tracker.Connect(_tenant, _user, "c1", Now);
        _tracker.Connect(Guid.NewGuid(), Guid.NewGuid(), "c2", Now);
        Assert.Single(_tracker.Snapshot(_tenant));
    }
}
