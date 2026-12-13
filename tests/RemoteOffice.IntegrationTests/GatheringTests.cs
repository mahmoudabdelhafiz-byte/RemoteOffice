using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

public class GatheringTests
{
    [Fact]
    public async Task Coffee_time_invites_everyone_online_and_never_moves_busy_people()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");
        await lina.InvokeAsync("SetStatus", PresenceStatus.Focus, 30);
        await sara.WaitForAsync("PresenceChanged", e => e.Id("userId") == lina.Id && e.Str("status") == "Focus");

        var started = await sara.InvokeAsync<GatheringStartedDto>("StartCoffeeTime");
        Assert.Equal([omar.Id], started.Invited);
        Assert.Equal([lina.Id], started.Busy);
        Assert.Equal(3, started.Offline.Count); // admin, youssef, nour

        var omarInvite = await omar.WaitForAsync("GatheringInvite");
        Assert.Equal(10, omarInvite.GetProperty("autoJoinSeconds").GetInt32());
        var linaInvite = await lina.WaitForAsync("GatheringInvite");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, linaInvite.GetProperty("autoJoinSeconds").ValueKind);

        // Omar joins; he and Sara are both in the lounge.
        var join = await omar.InvokeAsync<CallJoinDto>("JoinGathering", started.Id);
        Assert.Equal(started.Join.RoomId, join.RoomId);
        await sara.WaitForAsync("RoomOccupancyChanged", e => e.GetProperty("userIds").GetArrayLength() == 2);

        var again = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<GatheringStartedDto>("StartCoffeeTime"));
        Assert.Contains("few minutes ago", again.Message);
    }

    [Fact]
    public async Task Not_now_tells_the_organizer_and_strangers_cannot_join()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var meetingA = office!.Rooms.First(r => r.Name == "Meeting room A");

        var started = await sara.InvokeAsync<GatheringStartedDto>("StartMeeting", meetingA.Id, new[] { omar.Id }, "Gate API design");
        var invite = await omar.WaitForAsync("GatheringInvite");
        Assert.Equal("Gate API design", invite.Str("topic"));

        await omar.InvokeAsync("DeclineGathering", started.Id);
        var declined = await sara.WaitForAsync("GatheringDeclined");
        Assert.Equal("Omar Khaled", declined.Str("name"));

        var stranger = await Assert.ThrowsAsync<HubException>(() => lina.InvokeAsync<CallJoinDto>("JoinGathering", started.Id));
        Assert.Contains("isn't for you", stranger.Message);
    }

    [Fact]
    public async Task Meeting_checks_room_size_and_invitees_get_past_a_closed_door()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        await using var lina = await f.ConnectAsync("lina@demo.local");
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var meetingB = office!.Rooms.First(r => r.Name == "Meeting room B");
        await f.WithDbAsync(async db =>
        {
            var room = db.Rooms.Find(meetingB.Id)!;
            room.Capacity = 2;
            room.DoorClosed = true;
            await db.SaveChangesAsync();
        });

        var tooMany = await Assert.ThrowsAsync<HubException>(() =>
            sara.InvokeAsync<GatheringStartedDto>("StartMeeting", meetingB.Id, new[] { omar.Id, lina.Id }, null));
        Assert.Contains("fits 2", tooMany.Message);

        var started = await sara.InvokeAsync<GatheringStartedDto>("StartMeeting", meetingB.Id, new[] { omar.Id }, null);
        // Door is closed and Sara is inside, but Omar was invited, so he gets in.
        await omar.InvokeAsync<CallJoinDto>("JoinGathering", started.Id);
        // Lina wasn't invited: the closed door stops her.
        var closed = await Assert.ThrowsAsync<HubException>(() => lina.InvokeAsync<CallJoinDto>("EnterRoom", meetingB.Id));
        Assert.Contains("door is closed", closed.Message);
    }

    [Fact]
    public async Task Offline_meeting_invitees_get_a_direct_message()
    {
        using var f = new OfficeFactory();
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var nour = office!.Members.First(m => m.Email == "nour@demo.local");

        var started = await sara.InvokeAsync<GatheringStartedDto>("StartMeeting", office.Rooms.First(r => r.Type == RoomType.Meeting).Id,
            new[] { nour.Id }, "Design review");
        Assert.Equal([nour.Id], started.Offline);
        var message = await sara.WaitForAsync("MessageCreated");
        Assert.Contains("Design review", message.Str("body"));
    }
}
