using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.UnitTests;

/// <summary>Paperclip agents in the office: what their door shows, which offices to add or remove, and chat lines.</summary>
public class PaperclipRulesTests
{
    [Theory]
    [InlineData("running", "ready", "working")]
    [InlineData("idle", "ready", "idle")]
    [InlineData("active", null, "idle")]
    [InlineData("paused", "ready", "off")]
    [InlineData("pending_approval", "ready", "off")]
    [InlineData("error", "ready", "error")]
    [InlineData("idle", "verifying", "setting_up")]
    [InlineData("paused", "verifying", "setting_up")]
    [InlineData("terminated", "ready", "gone")]
    [InlineData("something new", "ready", "off")]
    public void Paperclip_status_becomes_an_office_state(string status, string? lifecycle, string expected) =>
        Assert.Equal(expected, PaperclipRules.StateFor(status, lifecycle));

    [Theory]
    [InlineData("working", PresenceStatus.Focus)]
    [InlineData("idle", PresenceStatus.Available)]
    [InlineData("off", PresenceStatus.Away)]
    [InlineData("error", PresenceStatus.Away)]
    [InlineData("setting_up", PresenceStatus.Away)]
    public void Working_shuts_the_door_and_free_opens_it(string state, PresenceStatus expected) =>
        Assert.Equal(expected, PaperclipRules.PresenceFor(state));

    [Theory]
    [InlineData("working", "BAR-3", "Design the login screen", "Working on BAR-3 · Design the login screen")]
    [InlineData("working", null, null, "Working")]
    [InlineData("idle", null, null, "Free for new work")]
    [InlineData("off", null, null, "Paused in Paperclip")]
    [InlineData("error", null, null, "Needs attention in Paperclip")]
    [InlineData("setting_up", null, null, "Setting up in Paperclip")]
    public void The_door_says_what_the_agent_is_doing(string state, string? key, string? title, string expected) =>
        Assert.Equal(expected, PaperclipRules.ActivityFor(state, key, title));

    [Fact]
    public void A_long_task_title_is_shortened_on_the_door()
    {
        var text = PaperclipRules.ActivityFor("working", "BAR-9", new string('x', 400));
        Assert.True(text.Length <= 160);
        Assert.EndsWith("…", text);
    }

    [Fact]
    public void Sync_adds_new_hires_and_removes_agents_that_left()
    {
        var existing = new Dictionary<string, Guid> { ["a1"] = Guid.NewGuid(), ["a2"] = Guid.NewGuid(), ["a3"] = Guid.NewGuid() };
        var remote = new[]
        {
            new PaperclipRules.RemoteAgent("a1", "idle"),
            new PaperclipRules.RemoteAgent("a2", "terminated"),
            new PaperclipRules.RemoteAgent("a4", "running"),
            new PaperclipRules.RemoteAgent("a5", "terminated"),
        };

        var plan = PaperclipRules.PlanSync(existing, remote);

        Assert.Equal(["a4"], plan.Add);
        Assert.Equal([existing["a2"], existing["a3"]], plan.Remove.OrderBy(g => g == existing["a3"]).ToList());
        Assert.Equal(["a1"], plan.Keep);
    }

    [Fact]
    public void Chat_lines_come_out_oldest_first_and_skip_empty_ones()
    {
        var t = DateTimeOffset.Parse("2026-12-30T09:00:00Z");
        var comments = new[]
        {
            new PaperclipRules.Comment("Done: it's darker now", true, t.AddMinutes(2)),
            new PaperclipRules.Comment("   ", true, t.AddMinutes(1.5)),
            new PaperclipRules.Comment(PaperclipRules.ChatBody("Sara Hassan", "Can you make it darker?"), false, t.AddMinutes(1)),
        };

        var lines = PaperclipRules.ChatLines(comments);

        Assert.Equal(2, lines.Count);
        Assert.Equal(("me", "Can you make it darker?"), (lines[0].From, lines[0].Text));
        Assert.Equal(("agent", "Done: it's darker now"), (lines[1].From, lines[1].Text));
    }

    [Fact]
    public void A_chat_message_carries_who_wrote_it_and_reads_back_without_it()
    {
        var body = PaperclipRules.ChatBody("Sara Hassan", "Hello");
        Assert.Contains("Sara Hassan", body);
        Assert.Equal("Hello", PaperclipRules.StripChatHeader(body));
        Assert.Equal("Plain comment", PaperclipRules.StripChatHeader("Plain comment"));
    }

    [Fact]
    public void Each_person_has_their_own_chat_ticket_with_each_agent()
    {
        var sara = Guid.NewGuid();
        Assert.Equal($"unifyri-chat={sara:N}", PaperclipRules.ChatLabelQuery(sara));
        Assert.Equal("Chat with Sara Hassan (Unifyri Office)", PaperclipRules.ChatTitle("Sara Hassan"));
    }
}
