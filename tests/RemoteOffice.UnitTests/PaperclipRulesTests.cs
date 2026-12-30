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
    [InlineData("pending_approval", "pending_approval", "waiting")]
    [InlineData("pending_approval", "ready", "waiting")]
    [InlineData("error", "ready", "error")]
    [InlineData("idle", "verifying", "setting_up")]
    [InlineData("paused", "verifying", "setting_up")]
    [InlineData("terminated", "ready", "gone")]
    [InlineData("something new", "ready", "off")]
    [InlineData("paused", "paused", "off")]
    public void Paperclip_status_becomes_an_office_state(string status, string? lifecycle, string expected) =>
        Assert.Equal(expected, PaperclipRules.StateFor(status, lifecycle));

    [Theory]
    [InlineData("paused", "paused", "budget", "budget")]
    [InlineData("paused", "ready", "budget", "budget")]
    [InlineData("paused", "paused", "manual", "off")]
    [InlineData("running", "ready", null, "working")]
    public void A_budget_stop_is_its_own_state(string status, string lifecycle, string? pauseReason, string expected) =>
        Assert.Equal(expected, PaperclipRules.StateFor(status, lifecycle, pauseReason));

    [Theory]
    [InlineData("working", PresenceStatus.Focus)]
    [InlineData("idle", PresenceStatus.Available)]
    [InlineData("off", PresenceStatus.Away)]
    [InlineData("error", PresenceStatus.Away)]
    [InlineData("setting_up", PresenceStatus.Away)]
    [InlineData("waiting", PresenceStatus.Away)]
    [InlineData("budget", PresenceStatus.Away)]
    public void Working_shuts_the_door_and_free_opens_it(string state, PresenceStatus expected) =>
        Assert.Equal(expected, PaperclipRules.PresenceFor(state));

    [Theory]
    [InlineData("working", "BAR-3", "Design the login screen", "Working on BAR-3 · Design the login screen")]
    [InlineData("working", null, null, "Working")]
    [InlineData("idle", null, null, "Free for new work")]
    [InlineData("off", null, null, "Paused in Paperclip")]
    [InlineData("error", null, null, "Needs attention in Paperclip")]
    [InlineData("setting_up", null, null, "Setting up in Paperclip")]
    [InlineData("waiting", null, null, "Waiting for approval in Paperclip")]
    [InlineData("budget", null, null, "Stopped: budget limit in Paperclip")]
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
        Assert.Equal($"unifyri-chat={sara:N}.nova", PaperclipRules.ChatLabelQuery(sara, "nova"));
        Assert.NotEqual(PaperclipRules.ChatLabelValue(sara, "nova"), PaperclipRules.ChatLabelValue(sara, "leo"));
        Assert.Equal("Chat: Sara Hassan and Nova (Unifyri Office)", PaperclipRules.ChatTitle("Sara Hassan", "Nova"));
    }

    [Fact]
    public void A_hire_needs_a_name_and_a_real_job_description()
    {
        Assert.Null(PaperclipRules.ValidateHire("Leo", "QA Engineer", "Test every feature Nova finishes.", 20));
        var errors = PaperclipRules.ValidateHire(" ", new string('t', 121), "Test", -1)!;
        Assert.Equal(["budget", "job", "name", "title"], errors.Keys.Order().ToList());
        Assert.Contains("job", PaperclipRules.ValidateHire("Leo", "QA", new string('x', PaperclipRules.MaxJobLength + 1), 20)!.Keys);
        Assert.Contains("budget", PaperclipRules.ValidateHire("Leo", "QA", "Test every feature.", PaperclipRules.MaxMonthlyBudget + 1)!.Keys);
    }

    [Theory]
    [InlineData("claude_local", "Claude Code")]
    [InlineData("codex_local", "Codex")]
    [InlineData("gemini_local", "Gemini CLI")]
    [InlineData("cursor", "Cursor")]
    [InlineData("opencode_local", "OpenCode")]
    [InlineData("process", null)]
    [InlineData("http", null)]
    [InlineData("openclaw_gateway", null)]
    [InlineData("headless", null)]
    public void Only_engines_that_work_without_extra_setup_are_offered(string type, string? label) =>
        Assert.Equal(label, PaperclipRules.EngineLabel(type));

    [Fact]
    public void Copying_a_teammates_setup_is_its_own_engine_choice()
    {
        Assert.Equal("copy:nova", PaperclipRules.CopyEngine("nova"));
        Assert.Equal("nova", PaperclipRules.CopiedAgentId("copy:nova"));
        Assert.Null(PaperclipRules.CopiedAgentId("claude_local"));
    }

    [Fact]
    public void The_job_summary_is_the_first_lines_kept_short()
    {
        Assert.Equal("Test every feature Nova finishes.", PaperclipRules.JobSummary("  Test every feature Nova finishes.\n\nWrite bugs as tasks.", 34));
        var s = PaperclipRules.JobSummary(new string('a', 900));
        Assert.True(s.Length <= PaperclipRules.MaxSummary);
        Assert.EndsWith("…", s);
    }

    [Fact]
    public void The_instructions_file_starts_with_who_the_agent_is()
    {
        var text = PaperclipRules.InstructionsFor("Leo", "QA Engineer", "Test every feature Nova finishes.");
        Assert.StartsWith("# Leo, QA Engineer", text);
        Assert.Contains("Test every feature Nova finishes.", text);
        Assert.Equal("Test every feature Nova finishes.", PaperclipRules.JobFromInstructions(text));
        Assert.Equal("Hand-written in Paperclip", PaperclipRules.JobFromInstructions("Hand-written in Paperclip"));
    }

    [Fact]
    public void Copying_a_setup_leaves_out_secrets_paperclip_hides()
    {
        var config = """{"command":"run","timeoutSec":120,"env":{"MODE":{"type":"plain","value":"fast"},"API_KEY":{"type":"plain","value":"***REDACTED***"},"TOKEN":"***REDACTED***"}}""";
        var copy = PaperclipRules.CopyableConfig(config);
        Assert.Equal("""{"command":"run","timeoutSec":120,"env":{"MODE":{"type":"plain","value":"fast"}}}""", copy);
        Assert.Equal("""{"command":"run"}""", PaperclipRules.CopyableConfig("""{"command":"run","apiKey":"***REDACTED***"}"""));
        Assert.Null(PaperclipRules.CopyableConfig(null));
        Assert.Null(PaperclipRules.CopyableConfig("not json"));
    }

    [Fact]
    public void A_title_taken_by_another_agents_open_ticket_gets_the_agents_name()
    {
        Assert.Equal("Test the login (Leo)", PaperclipRules.TitleFor("Test the login", "Leo"));
    }

    [Theory]
    [InlineData("cfo", true)]
    [InlineData("engineer", true)]
    [InlineData("general", true)]
    [InlineData("accountant", false)]
    [InlineData("", false)]
    public void Only_paperclips_roles_can_be_picked(string role, bool ok) => Assert.Equal(ok, PaperclipRules.IsRole(role));
}
