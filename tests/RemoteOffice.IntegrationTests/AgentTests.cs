using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime;

namespace RemoteOffice.IntegrationTests;

/// <summary>AI colleagues: a ReachFits marketing employee with its own office, live status on its door, and chat.</summary>
public class AgentTests
{
    private static readonly object Nadia = new
    {
        displayName = "Nadia",
        title = "Marketing employee",
        baseUrl = "https://reachfits.test",
        apiKey = "rf_emp_test-key",
    };

    private static async Task<MemberDto> AddNadiaAsync(Person admin)
    {
        var res = await admin.Http.PostAsJsonAsync("/api/admin/agents", Nadia);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<MemberDto>(OfficeFactory.Json))!;
    }

    [Fact]
    public async Task Admin_adds_an_ai_colleague_with_its_own_office()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.PostAsJsonAsync("/api/admin/agents", Nadia)).StatusCode);

        f.Agents.FailWith = "unauthorized";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/agents", Nadia)).StatusCode);
        f.Agents.FailWith = null;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/agents",
            new { displayName = "Nadia", title = "", baseUrl = "http://reachfits.test", apiKey = "k" })).StatusCode);

        var changed = sara.WaitForAsync("OfficeChanged");
        var nadia = await AddNadiaAsync(admin);
        Assert.True(nadia.IsAgent);
        await changed;

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Contains(office!.Members, m => m.Id == nadia.Id && m.IsAgent);
        var room = Assert.Single(office.Rooms, r => r.OwnerUserId == nadia.Id);
        Assert.Equal((RoomType.Private, 0, 3), (room.Type, room.X, room.Y));
        Assert.Equal("Nadia's office", room.Name);

        // The key is stored protected, never as typed
        var stored = await f.WithDbAsync(db => db.Users.FirstAsync(u => u.Id == nadia.Id));
        Assert.True(stored.IsAgent);
        Assert.NotNull(stored.AgentKeyProtected);
        Assert.DoesNotContain("rf_emp_test-key", stored.AgentKeyProtected!);
    }

    [Fact]
    public async Task The_door_follows_the_employees_status_in_reachfits()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        f.Agents.State = "working";
        f.Agents.Activity = "Researching companies for CardIQ (1 of 5 done)";
        var nadia = await AddNadiaAsync(admin);

        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nadia.Id && p.Str("status") == "Available");
        var status = await sara.WaitForAsync("AgentStatusChanged", s => s.Id("userId") == nadia.Id);
        Assert.Equal("working", status.Str("state"));
        Assert.Equal("Researching companies for CardIQ (1 of 5 done)", status.Str("activity"));

        f.Agents.State = "off";
        f.Agents.Activity = "Off work; back at 08:00";
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nadia.Id && p.Str("status") == "Away");

        // Late joiners get the status with the office
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Contains(office!.Agents, a => a.UserId == nadia.Id && a.State == "off");

        f.Agents.FailWith = "timeout";
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nadia.Id && p.Str("status") == "Offline");
        f.Agents.FailWith = null;
    }

    [Fact]
    public async Task Chat_goes_to_reachfits_with_the_askers_name()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var nadia = await AddNadiaAsync(admin);
        f.Agents.ChatReply = "Two drafts are waiting for your approval.";

        var res = await sara.Http.PostAsJsonAsync($"/api/agents/{nadia.Id}/chat", new { message = "Anything for me?" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var answer = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Two drafts are waiting for your approval.", answer.Str("reply"));
        var call = Assert.Single(f.Agents.Chats);
        Assert.Equal(("https://reachfits.test", "rf_emp_test-key", "Anything for me?", "Sara Hassan"), call);

        // Only AI colleagues chat this way
        Assert.Equal(HttpStatusCode.NotFound,
            (await sara.Http.PostAsJsonAsync($"/api/agents/{admin.Id}/chat", new { message = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await sara.Http.PostAsJsonAsync($"/api/agents/{nadia.Id}/chat", new { message = "  " })).StatusCode);

        f.Agents.FailWith = "timeout";
        Assert.Equal(HttpStatusCode.BadGateway,
            (await sara.Http.PostAsJsonAsync($"/api/agents/{nadia.Id}/chat", new { message = "hello?" })).StatusCode);
    }

    [Fact]
    public async Task You_chat_with_an_ai_colleague_instead_of_knocking()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var nadia = await AddNadiaAsync(admin);
        var error = await Assert.ThrowsAsync<HubException>(() => sara.InvokeAsync<KnockDto>("Knock", nadia.Id, "hi"));
        Assert.Contains("chat", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Removing_an_ai_colleague_removes_its_office()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var nadia = await AddNadiaAsync(admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.DeleteAsync($"/api/admin/agents/{nadia.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.DeleteAsync($"/api/admin/agents/{sara.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.DeleteAsync($"/api/admin/agents/{nadia.Id}")).StatusCode);

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.DoesNotContain(office!.Members, m => m.Id == nadia.Id);
        Assert.DoesNotContain(office.Rooms, r => r.OwnerUserId == nadia.Id);
    }
}

/// <summary>Stands in for ReachFits: answers status and chat calls and records them.</summary>
public sealed class FakeAgentClient : IAgentClient
{
    public string State { get; set; } = "idle";
    public string Activity { get; set; } = "Today's work is done";
    public string? FailWith { get; set; }
    public string ChatReply { get; set; } = "Hello!";
    public List<(string BaseUrl, string Key, string Message, string? Asker)> Chats { get; } = [];

    private AgentStatus Status() => new("Nadia", "Marketing employee", State, Activity, new AgentNeeds(0, 0, 0));

    public Task<AgentStatus> GetStatusAsync(string baseUrl, string apiKey, CancellationToken ct)
    {
        if (FailWith is not null) throw new AgentUnavailableException(FailWith);
        return Task.FromResult(Status());
    }

    public Task<AgentChatReply> ChatAsync(string baseUrl, string apiKey, string message, string? asker, CancellationToken ct)
    {
        if (FailWith is not null) throw new AgentUnavailableException(FailWith);
        lock (Chats) Chats.Add((baseUrl, apiKey, message, asker));
        return Task.FromResult(new AgentChatReply(ChatReply, Status()));
    }
}
