using RemoteOffice.Domain;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.UnitTests;

/// <summary>Knocks outside someone's work hours wait quietly, say why, and can still be answered.</summary>
public class WorkHoursKnockTests
{
    private static readonly WorkHours NineToSix = new(new(9, 0), new(18, 0), WorkHours.SundayToThursday, "Africa/Cairo");

    [Fact]
    public void The_knocker_is_told_why_the_knock_waits()
    {
        Assert.Equal("Omar has the door shut to focus. Your knock will ring when they open it.",
            KnockPolicy.QueueNote(PresenceStatus.Focus, inWorkHours: true, "Omar", NineToSix));
        Assert.Equal("Omar is in a meeting. Your knock will ring when they're out.",
            KnockPolicy.QueueNote(PresenceStatus.InMeeting, inWorkHours: true, "Omar", NineToSix));
        Assert.Equal("Omar's work hours are over (09:00–18:00 their time). They can see you're waiting and may let you in; otherwise your knock rings when they start.",
            KnockPolicy.QueueNote(PresenceStatus.Available, inWorkHours: false, "Omar", NineToSix));
    }

    [Fact]
    public void Only_knocks_held_for_work_hours_show_the_person_someone_is_waiting()
    {
        Assert.True(KnockPolicy.ShowsWaiting(PresenceStatus.Available, inWorkHours: false));
        Assert.True(KnockPolicy.ShowsWaiting(PresenceStatus.Away, inWorkHours: false));
        Assert.False(KnockPolicy.ShowsWaiting(PresenceStatus.Focus, inWorkHours: false));
        Assert.False(KnockPolicy.ShowsWaiting(PresenceStatus.InMeeting, inWorkHours: false));
        Assert.False(KnockPolicy.ShowsWaiting(PresenceStatus.Available, inWorkHours: true));
    }

    [Fact]
    public void A_waiting_knock_can_be_answered_before_it_rings()
    {
        var now = DateTimeOffset.Parse("2027-01-01T21:13:00Z");
        var accepted = Knock.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, now);
        accepted.Queue();
        accepted.Answer(KnockAnswer.Accept, now);
        Assert.Equal(KnockStatus.Accepted, accepted.Status);

        var declined = Knock.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, now);
        declined.Queue();
        declined.Answer(KnockAnswer.Decline, now);
        Assert.Equal(KnockStatus.Declined, declined.Status);

        // An answered knock can't be answered again
        Assert.Throws<DomainException>(() => declined.Answer(KnockAnswer.Accept, now));
    }

    [Theory]
    [InlineData("09:00", "18:00", new[] { 0, 1, 2, 3, 4 }, true)]
    [InlineData("22:00", "06:00", new[] { 5 }, true)]          // a night shift across midnight
    [InlineData("09:00", "09:00", new[] { 1 }, false)]         // no time at all
    [InlineData("09:00", "18:00", new int[0], false)]          // no days
    [InlineData("9am", "18:00", new[] { 1 }, false)]
    [InlineData("09:00", "18:00", new[] { 7 }, false)]         // days are 0 (Sunday) to 6 (Saturday)
    public void Work_hours_need_a_real_window_and_at_least_one_day(string start, string end, int[] days, bool ok) =>
        Assert.Equal(ok, WorkHours.TryParse(start, end, days, out _, out _, out _));

    [Fact]
    public void Days_become_the_stored_mask()
    {
        Assert.True(WorkHours.TryParse("09:00", "18:00", [0, 1, 2, 3, 4], out var s, out var e, out var mask));
        Assert.Equal((new TimeOnly(9, 0), new TimeOnly(18, 0), WorkHours.SundayToThursday), (s, e, mask));
        Assert.Equal([0, 1, 2, 3, 4], WorkHours.DaysOf(WorkHours.SundayToThursday));
    }

    [Fact]
    public void With_work_hours_off_being_online_means_being_in_the_office()
    {
        var friday11pm = DateTimeOffset.Parse("2027-01-01T21:13:00Z"); // Friday 23:13 in Cairo
        var user = new User { TimeZone = "Africa/Cairo", WorkStart = new(9, 0), WorkEnd = new(18, 0), WorkDays = WorkHours.SundayToThursday };

        Assert.False(user.UseWorkHours); // off unless the person turns it on
        Assert.True(user.IsInWorkHours(friday11pm));

        user.UseWorkHours = true;
        Assert.False(user.IsInWorkHours(friday11pm));
        Assert.True(user.IsInWorkHours(DateTimeOffset.Parse("2027-01-03T08:00:00Z"))); // Sunday 10:00 in Cairo
    }
}
