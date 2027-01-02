using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.UnitTests;

/// <summary>What the system notification says when someone knocks or invites you while the office isn't in front of you.</summary>
public class PushMessageTests
{
    [Fact]
    public void A_knock_says_who_and_why_and_offers_come_in_or_not_now()
    {
        var id = Guid.NewGuid();
        var m = PushMessages.Knock(id, "Sara Hassan", "Quick question about the gate API");
        Assert.Equal("Sara Hassan is knocking", m.Title);
        Assert.Equal("Quick question about the gate API", m.Body);
        Assert.Equal($"knock-{id:N}", m.Tag);
        Assert.Equal($"/?knock={id}", m.Url);
        Assert.Equal([("accept", "Come in"), ("decline", "Not now")], m.Actions.Select(a => (a.Action, a.Title)).ToList());
        Assert.True(m.RequireInteraction);
        Assert.InRange(m.TtlSeconds, 30, 300);
    }

    [Fact]
    public void A_knock_without_a_reason_still_reads_well_and_long_reasons_are_shortened()
    {
        Assert.Equal("Knock knock. Let them in?", PushMessages.Knock(Guid.NewGuid(), "Omar", null).Body);
        Assert.Equal("Knock knock. Let them in?", PushMessages.Knock(Guid.NewGuid(), "Omar", "  ").Body);
        var body = PushMessages.Knock(Guid.NewGuid(), "Omar", new string('x', 500)).Body;
        Assert.True(body.Length <= 140);
        Assert.EndsWith("…", body);
    }

    [Fact]
    public void Invitations_say_what_and_where_and_offer_join()
    {
        var id = Guid.NewGuid();
        var meeting = PushMessages.Invite(id, GatheringKind.Meeting, "Sara Hassan", "Meeting room", "Berth plan review");
        Assert.Equal("Sara Hassan invites you to a meeting", meeting.Title);
        Assert.Equal("Berth plan review · Meeting room", meeting.Body);
        Assert.Equal($"/?gathering={id}", meeting.Url);
        Assert.Equal([("join", "Join"), ("decline", "Not now")], meeting.Actions.Select(a => (a.Action, a.Title)).ToList());

        var coffee = PushMessages.Invite(id, GatheringKind.Coffee, "Omar", "Lounge", null);
        Assert.Equal("Coffee time with Omar", coffee.Title);
        Assert.Equal("In the Lounge", coffee.Body);
    }
}
