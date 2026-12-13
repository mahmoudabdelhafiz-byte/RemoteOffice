using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

public class KnockAndCallTests
{
    [Fact]
    public async Task Sign_in_and_load_the_office()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.LoginAsync("sara@demo.local");

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Equal(9, office!.Rooms.Count);
        Assert.Equal(6, office.Members.Count);
        Assert.Equal("Demo Company", office.Branding.CompanyName);

        var catalog = await sara.Http.GetFromJsonAsync<List<CatalogItemDto>>("/api/decor/catalog", OfficeFactory.Json);
        Assert.Equal(36, catalog!.Count);
    }

    [Fact]
    public async Task Unknown_email_and_missing_token_are_refused()
    {
        using var f = new OfficeFactory();
        var http = f.CreateClient();
        var login = await http.PostAsJsonAsync("/api/auth/dev-login", new { email = "nobody@demo.local" });
        Assert.Equal(System.Net.HttpStatusCode.NotFound, login.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await http.GetAsync("/api/office")).StatusCode);

        var hub = f.NewHub(token: null);
        await Assert.ThrowsAnyAsync<Exception>(() => hub.StartAsync());
    }

    [Fact]
    public async Task Knock_rings_everyone_sees_the_walk_and_come_in_starts_a_call()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, "Quick question about the gate API");
        Assert.Equal(KnockStatus.Pending, knock.Status);

        var received = await omar.WaitForAsync("KnockReceived");
        Assert.Equal("Quick question about the gate API", received.Str("reason"));

        // The whole floor sees Sara at Omar's door, but not why she's there.
        var onFloor = await lina.WaitForAsync("DoorKnock", e => e.Id("fromUserId") == sara.Id);
        Assert.False(onFloor.TryGetProperty("reason", out _));
        Assert.Equal(omar.Id, onFloor.Id("toUserId"));

        await omar.InvokeAsync<KnockDto>("AnswerKnock", knock.Id, KnockAnswer.Accept);
        var saraCall = await sara.WaitForAsync("CallReady");
        var omarCall = await omar.WaitForAsync("CallReady");
        Assert.Equal(saraCall.Str("liveKitRoom"), omarCall.Str("liveKitRoom"));
        Assert.NotEqual(saraCall.Str("token"), omarCall.Str("token"));

        // Sara is shown inside Omar's office; both show as in a call.
        await lina.WaitForAsync("RoomOccupancyChanged", e => e.GetProperty("userIds").EnumerateArray().Any(u => u.GetGuid() == sara.Id));
        await lina.WaitForAsync("PresenceChanged", e => e.Id("userId") == omar.Id && e.Str("status") == "InMeeting");

        await sara.InvokeAsync("LeaveCall", saraCall.Id("callId"));
        await omar.InvokeAsync("LeaveCall", omarCall.Id("callId"));
        await lina.WaitForAsync("PresenceChanged", e => e.Id("userId") == omar.Id && e.Str("status") == "Available");

        var call = await f.WithDbAsync(db => Task.FromResult(db.CallSessions.Single()));
        Assert.NotNull(call.EndedAt);
    }

    [Fact]
    public async Task Knock_on_someone_in_focus_waits_and_rings_when_they_are_free()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");

        await omar.InvokeAsync("SetStatus", PresenceStatus.Focus, 60);
        await sara.WaitForAsync("PresenceChanged", e => e.Id("userId") == omar.Id && e.Str("status") == "Focus");

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        Assert.True(knock.Queued);
        Assert.True(await omar.NeverGetsAsync("KnockReceived"), "knock rang during Focus");

        await omar.InvokeAsync("SetStatus", PresenceStatus.Available, null);
        await omar.WaitForAsync("KnockReceived", timeoutMs: 6000);
        await sara.WaitForAsync("KnockAnswered", e => e.Str("note").Contains("ringing"));
    }

    [Fact]
    public async Task Not_now_tells_the_knocker_and_offline_knock_leaves_a_message()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        await omar.WaitForAsync("KnockReceived");
        await omar.InvokeAsync<KnockDto>("AnswerKnock", knock.Id, KnockAnswer.Decline);
        var answer = await sara.WaitForAsync("KnockAnswered");
        Assert.Equal("Declined", answer.Str("status"));

        // Nour is offline: nothing rings, she gets a direct message instead.
        var nourId = await f.WithDbAsync(db => Task.FromResult(db.Users.Single(u => u.Email == "nour@demo.local").Id));
        var offline = await sara.InvokeAsync<KnockDto>("Knock", nourId, "Can we pair on tests?");
        Assert.Equal(KnockStatus.Expired, offline.Status);
        var message = await sara.WaitForAsync("MessageCreated");
        Assert.Contains("Can we pair on tests?", message.Str("body"));
    }

    [Fact]
    public async Task Cannot_knock_on_your_own_door_or_answer_someone_elses_knock()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");

        var own = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<KnockDto>("Knock", sara.Id, null));
        Assert.Contains("own door", own.Message);

        var knock = await sara.InvokeAsync<KnockDto>("Knock", omar.Id, null);
        var steal = await Assert.ThrowsAsync<HubException>(() => lina.InvokeAsync<KnockDto>("AnswerKnock", knock.Id, KnockAnswer.Accept));
        Assert.Contains("isn't for you", steal.Message);
    }

    [Fact]
    public async Task Private_offices_need_a_knock_and_meeting_rooms_check_capacity()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);

        var omarsOffice = office!.Rooms.First(r => r.Type == RoomType.Private && r.OwnerUserId != sara.Id);
        var err = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<CallJoinDto>("EnterRoom", omarsOffice.Id));
        Assert.Contains("Knock", err.Message);

        var meetingB = office.Rooms.First(r => r.Name == "Meeting room B");
        await f.WithDbAsync(async db => { db.Rooms.Find(meetingB.Id)!.Capacity = 1; await db.SaveChangesAsync(); });
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await sara.InvokeAsync<CallJoinDto>("EnterRoom", meetingB.Id);
        var full = await Assert.ThrowsAsync<HubException>(() => omar.InvokeAsync<CallJoinDto>("EnterRoom", meetingB.Id));
        Assert.Contains("full", full.Message);
    }

    [Fact]
    public async Task Chat_reaches_the_lounge_and_direct_messages_stay_private()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");

        await sara.InvokeAsync<MessageDto>("SendMessage", ChannelType.Lounge, Guid.Empty, "Morning all");
        await lina.WaitForAsync("MessageCreated", e => e.Str("body") == "Morning all");

        await sara.InvokeAsync<MessageDto>("SendMessage", ChannelType.Direct, omar.Id, "Just between us");
        await omar.WaitForAsync("MessageCreated", e => e.Str("body") == "Just between us");
        Assert.True(await lina.NeverGetsAsync("MessageCreated", e => e.Str("body") == "Just between us"));

        var history = await lina.Http.GetFromJsonAsync<List<MessageDto>>("/api/chat?channel=Lounge", OfficeFactory.Json);
        Assert.Single(history!);
    }
}
