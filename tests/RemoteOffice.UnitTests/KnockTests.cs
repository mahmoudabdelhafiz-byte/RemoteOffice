using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.UnitTests;

public class KnockTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();

    private static Knock Ringing()
    {
        var k = Knock.Create(Tenant, Guid.NewGuid(), Guid.NewGuid(), "Quick question", Now);
        k.Deliver(Now);
        return k;
    }

    [Fact]
    public void Cannot_knock_on_own_door()
    {
        var me = Guid.NewGuid();
        Assert.Throws<DomainException>(() => Knock.Create(Tenant, me, me, null, Now));
    }

    [Fact]
    public void Reason_is_trimmed_and_capped()
    {
        var k = Knock.Create(Tenant, Guid.NewGuid(), Guid.NewGuid(), "  " + new string('a', 300) + "  ", Now);
        Assert.Equal(Knock.MaxReasonLength, k.Reason!.Length);
        Assert.Null(Knock.Create(Tenant, Guid.NewGuid(), Guid.NewGuid(), "   ", Now).Reason);
    }

    [Fact]
    public void Accept_closes_the_knock()
    {
        var k = Ringing();
        k.Answer(KnockAnswer.Accept, Now.AddSeconds(5));
        Assert.Equal(KnockStatus.Accepted, k.Status);
        Assert.False(k.IsOpen);
        Assert.Throws<DomainException>(() => k.Answer(KnockAnswer.Decline, Now.AddSeconds(6)));
    }

    [Fact]
    public void Snooze_rings_again_after_five_minutes()
    {
        var k = Ringing();
        k.Answer(KnockAnswer.InFiveMinutes, Now);
        Assert.Equal(KnockStatus.Snoozed, k.Status);
        Assert.False(k.ShouldRingAgain(Now.AddMinutes(4)));
        Assert.True(k.ShouldRingAgain(Now.AddMinutes(5)));

        k.Deliver(Now.AddMinutes(5));
        Assert.Equal(KnockStatus.Pending, k.Status);
    }

    [Fact]
    public void Ringing_knock_expires_after_a_minute()
    {
        var k = Ringing();
        Assert.False(k.ShouldExpire(Now.AddSeconds(59)));
        Assert.True(k.ShouldExpire(Now.AddSeconds(60)));
        k.Expire();
        Assert.Equal(KnockStatus.Expired, k.Status);
    }

    [Fact]
    public void Queued_knock_never_expires_but_can_still_be_answered()
    {
        var k = Knock.Create(Tenant, Guid.NewGuid(), Guid.NewGuid(), null, Now);
        k.Queue();
        Assert.False(k.ShouldExpire(Now.AddHours(3)));
        // The person may let someone in before the knock rings (e.g. outside their work hours).
        k.Answer(KnockAnswer.Accept, Now);
        Assert.Equal(KnockStatus.Accepted, k.Status);
        Assert.False(k.Queued);
    }

    [Fact]
    public void Only_the_knocker_can_cancel()
    {
        var k = Ringing();
        Assert.Throws<DomainException>(() => k.Cancel(k.ToUserId));
        k.Cancel(k.FromUserId);
        Assert.Equal(KnockStatus.Cancelled, k.Status);
    }

    [Theory]
    [InlineData(PresenceStatus.Available, true, KnockDelivery.Ring)]
    [InlineData(PresenceStatus.Away, true, KnockDelivery.Ring)]
    [InlineData(PresenceStatus.Focus, true, KnockDelivery.Queue)]
    [InlineData(PresenceStatus.InMeeting, true, KnockDelivery.Queue)]
    [InlineData(PresenceStatus.Available, false, KnockDelivery.Queue)]
    [InlineData(PresenceStatus.Offline, true, KnockDelivery.Unreachable)]
    public void Policy_decides_how_a_knock_is_delivered(PresenceStatus status, bool inWorkHours, KnockDelivery expected) =>
        Assert.Equal(expected, KnockPolicy.Decide(status, inWorkHours));

    [Fact]
    public void Queued_knocks_release_only_when_free_and_at_work()
    {
        Assert.True(KnockPolicy.CanReleaseQueued(PresenceStatus.Available, true));
        Assert.False(KnockPolicy.CanReleaseQueued(PresenceStatus.Focus, true));
        Assert.False(KnockPolicy.CanReleaseQueued(PresenceStatus.Available, false));
    }
}
