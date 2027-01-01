using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

/// <summary>People set their own work hours; a knock outside them waits quietly, shows up for the person, and can be answered.</summary>
public class WorkHoursTests
{
    /// <summary>Every day except today (in the person's zone), so "now" is outside their hours.</summary>
    private static int[] AllDaysButToday(string zone)
    {
        var today = (int)TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DayOfWeek;
        return Enumerable.Range(0, 7).Where(d => d != today).ToArray();
    }

    [Fact]
    public async Task People_set_their_own_work_hours()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");

        var changed = omar.WaitForAsync("OfficeChanged");
        var res = await sara.Http.PutAsJsonAsync("/api/me/work-hours", new { enabled = true, start = "08:30", end = "16:30", days = new[] { 0, 1, 2, 3, 4 } });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        await changed;

        var me = (await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json))!.Members.Single(m => m.Id == sara.Id);
        Assert.Equal(("08:30", "16:30"), (me.WorkStart, me.WorkEnd));
        Assert.Equal([0, 1, 2, 3, 4], me.WorkDays);
        Assert.True(me.UseWorkHours);

        // Turned off: the hours are kept, but being online is enough
        Assert.Equal(HttpStatusCode.NoContent, (await sara.Http.PutAsJsonAsync("/api/me/work-hours",
            new { enabled = false, start = "08:30", end = "16:30", days = new[] { 0, 1, 2, 3, 4 } })).StatusCode);
        me = (await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json))!.Members.Single(m => m.Id == sara.Id);
        Assert.Equal((false, "08:30"), (me.UseWorkHours, me.WorkStart));

        Assert.Equal(HttpStatusCode.BadRequest, (await sara.Http.PutAsJsonAsync("/api/me/work-hours", new { start = "09:00", end = "09:00", days = new[] { 1 } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sara.Http.PutAsJsonAsync("/api/me/work-hours", new { start = "09:00", end = "17:00", days = Array.Empty<int>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sara.Http.PutAsJsonAsync("/api/me/work-hours", new { start = "9am", end = "17:00", days = new[] { 1 } })).StatusCode);
    }

    [Fact]
    public async Task A_knock_outside_work_hours_waits_quietly_and_the_person_can_still_let_them_in()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        var zone = await f.WithDbAsync(db => db.Users.Where(u => u.Id == omar.Id).Select(u => u.TimeZone).SingleAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await omar.Http.PutAsJsonAsync("/api/me/work-hours",
            new { enabled = true, start = "00:00", end = "23:59", days = AllDaysButToday(zone) })).StatusCode);

        var waiting = omar.WaitForAsync("KnockWaiting");
        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, "Quick question");
        Assert.True(knock.Queued);
        Assert.StartsWith("Omar", knock.Note);
        Assert.Contains("work hours are over", knock.Note);

        // Omar sees a quiet card (no ring) and lets Sara in
        var card = await waiting;
        Assert.Equal(knock.Id, card.Id("id"));
        Assert.True(await omar.NeverGetsAsync("KnockReceived", waitMs: 1500), "an out-of-hours knock rang");
        await omar.InvokeAsync<KnockDto>("AnswerKnock", knock.Id, KnockAnswer.Accept);
        await sara.WaitForAsync("KnockAnswered", e => e.Str("note").Contains("come in"));
    }

    [Fact]
    public async Task With_work_hours_off_a_knock_rings_whenever_the_person_is_online()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        var zone = await f.WithDbAsync(db => db.Users.Where(u => u.Id == omar.Id).Select(u => u.TimeZone).SingleAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await omar.Http.PutAsJsonAsync("/api/me/work-hours",
            new { enabled = false, start = "00:00", end = "23:59", days = AllDaysButToday(zone) })).StatusCode);

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        Assert.False(knock.Queued);
        await omar.WaitForAsync("KnockReceived");
    }

    [Fact]
    public async Task A_closed_door_still_holds_knocks_silently()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await omar.InvokeAsync("SetStatus", PresenceStatus.Focus, 60);
        await sara.WaitForAsync("PresenceChanged", e => e.Id("userId") == omar.Id && e.Str("status") == "Focus");

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        Assert.Contains("door shut to focus", knock.Note);
        Assert.True(await omar.NeverGetsAsync("KnockWaiting", waitMs: 1500), "a focus knock disturbed the person");
    }
}
