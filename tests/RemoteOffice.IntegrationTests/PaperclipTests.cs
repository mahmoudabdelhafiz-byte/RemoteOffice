using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.IntegrationTests;

/// <summary>
/// Paperclip: a company of AI agents run in Paperclip gets offices in Unifyri Office. Doors follow their live work,
/// people chat with them (as comments on a ticket), give them tasks, and admins can pause or resume them.
/// </summary>
public class PaperclipTests
{
    private static readonly object Connect = new { baseUrl = "https://paperclip.test", apiKey = "pcp_board_test", companyId = "co-1" };

    private static async Task<IReadOnlyList<MemberDto>> ConnectAsync(OfficeFactory f, Person admin)
    {
        var res = await admin.Http.PutAsJsonAsync("/api/admin/paperclip", Connect);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var office = await admin.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        return office!.Members.Where(m => m.AgentSource == "paperclip").ToList();
    }

    [Fact]
    public async Task Admin_connects_a_paperclip_company_and_each_agent_gets_an_office()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");

        // Choosing the company: the key is checked and the companies listed
        var companies = await admin.Http.PostAsJsonAsync("/api/admin/paperclip/companies",
            new { baseUrl = "https://paperclip.test", apiKey = "pcp_board_test" });
        Assert.Equal(HttpStatusCode.OK, companies.StatusCode);
        var list = await companies.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Barmageyat AI Studio", list[0].Str("name"));

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.PutAsJsonAsync("/api/admin/paperclip", Connect)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync("/api/admin/paperclip",
            new { baseUrl = "http://paperclip.test", apiKey = "k", companyId = "co-1" })).StatusCode);
        f.Paperclip.FailWith = "unauthorized";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync("/api/admin/paperclip", Connect)).StatusCode);
        f.Paperclip.FailWith = null;

        var changed = sara.WaitForAsync("OfficeChanged");
        var agents = await ConnectAsync(f, admin);
        await changed;

        Assert.Equal(["Atlas", "Mira", "Nova"], agents.Select(a => a.DisplayName).Order().ToList());
        Assert.All(agents, a => Assert.True(a.IsAgent));
        Assert.Equal("Backend Engineer", agents.Single(a => a.DisplayName == "Nova").Title);
        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Contains(office!.Rooms, r => r.Name == "Nova's office" && agents.Any(a => a.Id == r.OwnerUserId));

        var link = await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/paperclip");
        Assert.Equal("Barmageyat AI Studio", link.Str("companyName"));
        Assert.DoesNotContain("pcp_board_test", link.GetRawText());

        // The key is stored protected
        var stored = await f.WithDbAsync(db => db.PaperclipLinks.SingleAsync());
        Assert.DoesNotContain("pcp_board_test", stored.KeyProtected);

        // Connecting again doesn't duplicate offices
        Assert.Equal(3, (await ConnectAsync(f, admin)).Count);
    }

    [Fact]
    public async Task Doors_follow_what_each_agent_is_doing_in_paperclip()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var nova = (await ConnectAsync(f, admin)).Single(a => a.DisplayName == "Nova");

        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nova.Id && p.Str("status") == "Available");

        f.Paperclip.StartRun("nova", "BAR-1", "Add a health endpoint");
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nova.Id && p.Str("status") == "Focus");
        var status = await sara.WaitForAsync("AgentStatusChanged", s => s.Id("userId") == nova.Id && s.Str("state") == "working");
        Assert.Equal("Working on BAR-1 · Add a health endpoint", status.Str("activity"));

        f.Paperclip.FinishRun("nova");
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nova.Id && p.Str("status") == "Available");

        f.Paperclip.SetStatus("nova", "paused");
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nova.Id && p.Str("status") == "Away");

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.Contains(office!.Agents, a => a.UserId == nova.Id && a.State == "off");

        f.Paperclip.FailWith = "timeout";
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == nova.Id && p.Str("status") == "Offline");
        f.Paperclip.FailWith = null;
    }

    [Fact]
    public async Task New_hires_get_an_office_and_agents_that_leave_lose_theirs()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var before = await ConnectAsync(f, admin);
        var mira = before.Single(a => a.DisplayName == "Mira");

        f.Paperclip.Hire("leo", "Leo", "QA Engineer");
        f.Paperclip.SetStatus("mira", "terminated");
        await sara.WaitForAsync("OfficeChanged");

        var office = await WaitForAsync(async () =>
        {
            var o = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
            return o!.Members.Any(m => m.DisplayName == "Leo") && o.Members.All(m => m.Id != mira.Id) ? o : null;
        });
        Assert.Contains(office.Rooms, r => r.Name == "Leo's office");
        Assert.DoesNotContain(office.Rooms, r => r.OwnerUserId == mira.Id);
    }

    [Fact]
    public async Task Chat_messages_become_comments_on_a_ticket_and_replies_come_back()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await using var omar = await f.ConnectAsync("omar@demo.local");
        var nova = (await ConnectAsync(f, admin)).Single(a => a.DisplayName == "Nova");

        var res = await sara.Http.PostAsJsonAsync($"/api/agents/{nova.Id}/chat", new { message = "Can you add a health endpoint?" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var answer = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(answer.GetProperty("pending").GetBoolean());

        var ticket = Assert.Single(f.Paperclip.Issues.Values);
        Assert.Equal(("nova", "Chat: Sara Hassan and Nova (Unifyri Office)"), (ticket.AgentId, ticket.Title));
        Assert.Equal($"{sara.Id:N}.nova", ticket.Labels["unifyri-chat"]);
        Assert.Contains("Can you add a health endpoint?", ticket.Comments.Single().Body);
        Assert.Contains("Sara Hassan", ticket.Comments.Single().Body);

        // A second message goes to the same ticket; another person gets their own
        await sara.Http.PostAsJsonAsync($"/api/agents/{nova.Id}/chat", new { message = "Thanks!" });
        await omar.Http.PostAsJsonAsync($"/api/agents/{nova.Id}/chat", new { message = "Hi Nova" });
        Assert.Equal(2, f.Paperclip.Issues.Count);
        Assert.Equal(2, ticket.Comments.Count);

        f.Paperclip.AgentReplies(ticket.Id, "Done: added GET /health");
        var lines = await sara.Http.GetFromJsonAsync<JsonElement>($"/api/agents/{nova.Id}/messages");
        Assert.Equal(3, lines.GetArrayLength());
        Assert.Equal(("me", "Can you add a health endpoint?"), (lines[0].Str("from"), lines[0].Str("text")));
        Assert.Equal(("agent", "Done: added GET /health"), (lines[2].Str("from"), lines[2].Str("text")));

        // Omar only sees his own conversation
        var omars = await omar.Http.GetFromJsonAsync<JsonElement>($"/api/agents/{nova.Id}/messages");
        Assert.Equal("Hi Nova", Assert.Single(omars.EnumerateArray()).Str("text"));

        // Sara's chat with Atlas is a separate ticket from her chat with Nova
        var atlas = (await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json))!.Members.Single(m => m.DisplayName == "Atlas");
        await sara.Http.PostAsJsonAsync($"/api/agents/{atlas.Id}/chat", new { message = "Hi Atlas" });
        Assert.Equal(3, f.Paperclip.Issues.Count);
        Assert.Equal("Hi Atlas", Assert.Single((await sara.Http.GetFromJsonAsync<JsonElement>($"/api/agents/{atlas.Id}/messages")).EnumerateArray()).Str("text"));

        f.Paperclip.FailWith = "timeout";
        Assert.Equal(HttpStatusCode.BadGateway,
            (await sara.Http.PostAsJsonAsync($"/api/agents/{nova.Id}/chat", new { message = "hello?" })).StatusCode);
    }

    [Fact]
    public async Task Anyone_can_give_an_agent_a_task_and_admins_can_pause_and_resume_it()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var mira = (await ConnectAsync(f, admin)).Single(a => a.DisplayName == "Mira");

        var res = await sara.Http.PostAsJsonAsync($"/api/paperclip/agents/{mira.Id}/tasks", new { title = "Design the login screen" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith("BAR-", (await res.Content.ReadFromJsonAsync<JsonElement>()).Str("identifier"));
        var task = Assert.Single(f.Paperclip.Issues.Values);
        Assert.Equal(("mira", "Design the login screen"), (task.AgentId, task.Title));
        Assert.Contains("Given by Sara Hassan", task.Description);

        // Paperclip hands back the open ticket with the same title: the same task again stays one task…
        var again = await (await sara.Http.PostAsJsonAsync($"/api/paperclip/agents/{mira.Id}/tasks", new { title = "Design the login screen" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(task.Identifier, again.Str("identifier"));
        Assert.Single(f.Paperclip.Issues);
        // …and the same title for another agent gets that agent's name, never Mira's ticket
        var atlas = (await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json))!.Members.Single(m => m.DisplayName == "Atlas");
        var forAtlas = await (await sara.Http.PostAsJsonAsync($"/api/paperclip/agents/{atlas.Id}/tasks", new { title = "Design the login screen" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Design the login screen (Atlas)", forAtlas.Str("title"));
        Assert.Equal("atlas", f.Paperclip.Issues.Values.Single(i => i.Identifier == forAtlas.Str("identifier")).AgentId);
        f.Paperclip.Issues.Clear();
        Assert.Empty(task.Labels);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await sara.Http.PostAsJsonAsync($"/api/paperclip/agents/{mira.Id}/tasks", new { title = " " })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.PostAsync($"/api/admin/paperclip/agents/{mira.Id}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.PostAsync($"/api/admin/paperclip/agents/{mira.Id}/pause", null)).StatusCode);
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == mira.Id && p.Str("status") == "Away");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.PostAsync($"/api/admin/paperclip/agents/{mira.Id}/resume", null)).StatusCode);
        Assert.Equal(["pause:mira", "resume:mira"], f.Paperclip.Controls);

        // Not for ReachFits colleagues or people
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.PostAsync($"/api/admin/paperclip/agents/{sara.Id}/pause", null)).StatusCode);
    }

    [Fact]
    public async Task Disconnecting_paperclip_removes_the_agents_offices()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await ConnectAsync(f, admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.DeleteAsync("/api/admin/paperclip")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.DeleteAsync("/api/admin/paperclip")).StatusCode);

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        Assert.DoesNotContain(office!.Members, m => m.AgentSource == "paperclip");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.GetAsync("/api/admin/paperclip")).StatusCode);
    }

    private static object Hire(string engine, Guid? reportsTo = null, string name = "Leo", string? role = "qa") => new
    {
        name, title = "QA Engineer", role, reportsToUserId = reportsTo, engine, monthlyBudget = 20,
        job = "Test every feature Nova finishes.\nWrite each bug as a task for Nova and tell Atlas on Fridays what is left.",
    };

    [Fact]
    public async Task Admin_hires_an_agent_with_a_job_description_and_it_gets_an_office()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        var atlas = (await ConnectAsync(f, admin)).Single(a => a.DisplayName == "Atlas");

        var options = await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/paperclip/hire-options");
        var engines = options.GetProperty("engines").EnumerateArray().Select(e => (e.Str("id"), e.Str("label"))).ToList();
        Assert.Contains(("claude_local", "Claude Code"), engines);
        Assert.Contains(("copy:nova", "Same setup as Nova"), engines);
        Assert.DoesNotContain(engines, e => e.Item1 == "process");
        Assert.Contains(options.GetProperty("managers").EnumerateArray(), m => m.Id("userId") == atlas.Id && m.Str("name") == "Atlas");

        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local", name: " "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("made_up"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local", role: "accountant"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local", sara.Id))).StatusCode);

        var changed = sara.WaitForAsync("OfficeChanged");
        var res = await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local", atlas.Id));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var hired = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("hired", hired.Str("status"));
        await changed;

        var hire = Assert.Single(f.Paperclip.Hires);
        Assert.Equal(("Leo", "QA Engineer", "atlas", 2000, "claude_local"), (hire.Name, hire.Title, hire.ReportsTo, hire.BudgetMonthlyCents, hire.AdapterType));
        Assert.Equal("qa", hire.Role);
        Assert.Equal("Test every feature Nova finishes.", hire.Capabilities);
        Assert.Contains("Write each bug as a task for Nova", f.Paperclip.Instructions["leo"]);
        Assert.StartsWith("# Leo, QA Engineer", f.Paperclip.Instructions["leo"]);

        var office = await sara.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var leo = office!.Members.Single(m => m.DisplayName == "Leo");
        Assert.Equal(leo.Id, hired.Id("userId"));
        Assert.Contains(office.Rooms, r => r.Name == "Leo's office" && r.OwnerUserId == leo.Id);

        // Reading and changing the job later
        var job = await admin.Http.GetFromJsonAsync<JsonElement>($"/api/admin/paperclip/agents/{leo.Id}/job");
        Assert.StartsWith("Test every feature Nova finishes.", job.Str("text"));
        Assert.True(job.GetProperty("editable").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.PutAsJsonAsync($"/api/admin/paperclip/agents/{leo.Id}/job",
            new { text = "Test the mobile app too.\nReport to Atlas daily." })).StatusCode);
        Assert.Contains("Test the mobile app too.", f.Paperclip.Instructions["leo"]);
        Assert.Equal("Test the mobile app too.", f.Paperclip.Capabilities["leo"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await sara.Http.GetAsync($"/api/admin/paperclip/agents/{leo.Id}/job")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync($"/api/admin/paperclip/agents/{leo.Id}/job", new { text = "" })).StatusCode);
    }

    [Fact]
    public async Task A_hire_can_copy_a_teammates_setup_and_its_job_goes_where_the_engine_reads_it()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await ConnectAsync(f, admin);

        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("copy:nova", role: null))).StatusCode);

        var hire = Assert.Single(f.Paperclip.Hires);
        Assert.Equal("general", hire.Role);
        Assert.Equal("process", hire.AdapterType);
        Assert.Equal("""{"command":"run-agent"}""", hire.AdapterConfigJson);
        // This engine has no instructions file: the whole job goes into the agent's capabilities instead.
        Assert.False(f.Paperclip.Instructions.ContainsKey("leo"));
        Assert.Contains("Write each bug as a task for Nova", f.Paperclip.Capabilities["leo"]);

        var office = await admin.Http.GetFromJsonAsync<OfficeDto>("/api/office", OfficeFactory.Json);
        var leo = office!.Members.Single(m => m.DisplayName == "Leo");
        var job = await admin.Http.GetFromJsonAsync<JsonElement>($"/api/admin/paperclip/agents/{leo.Id}/job");
        Assert.False(job.GetProperty("editable").GetBoolean());
        Assert.Contains("Write each bug as a task for Nova", job.Str("text"));
    }

    [Fact]
    public async Task When_paperclip_needs_approval_the_new_agents_door_says_it_is_waiting()
    {
        using var f = new OfficeFactory();
        await using var admin = await f.ConnectAsync("admin@demo.local");
        await using var sara = await f.ConnectAsync("sara@demo.local");
        await ConnectAsync(f, admin);
        f.Paperclip.RequireApproval = true;

        var res = await admin.Http.PostAsJsonAsync("/api/admin/paperclip/agents", Hire("claude_local"));
        var hired = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("waiting_approval", hired.Str("status"));
        var leo = hired.Id("userId");

        var status = await sara.WaitForAsync("AgentStatusChanged", s => s.Id("userId") == leo && s.Str("state") == "waiting");
        Assert.Equal("Waiting for approval in Paperclip", status.Str("activity"));

        f.Paperclip.Approve("leo");
        await sara.WaitForAsync("PresenceChanged", p => p.Id("userId") == leo && p.Str("status") == "Available");
    }

    private static async Task<T> WaitForAsync<T>(Func<Task<T?>> probe) where T : class
    {
        for (var i = 0; i < 60; i++)
        {
            if (await probe() is { } found) return found;
            await Task.Delay(100);
        }
        throw new TimeoutException("Condition not met in time");
    }
}

/// <summary>Stands in for a Paperclip server: a company with three agents, live runs, tickets and comments.</summary>
public sealed class FakePaperclipClient : IPaperclipClient
{
    public sealed class FakeIssue
    {
        public string Id { get; init; } = "";
        public string Identifier { get; init; } = "";
        public string AgentId { get; init; } = "";
        public string Title { get; init; } = "";
        public string? Description { get; init; }
        public Dictionary<string, string> Labels { get; init; } = [];
        public List<PaperclipComment> Comments { get; } = [];
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, PaperclipAgent> _agents = new()
    {
        ["atlas"] = new("atlas", "Atlas", "CEO", "ceo", "idle", "ready", null, "claude_local", "{}"),
        ["nova"] = new("nova", "Nova", "Backend Engineer", "engineer", "idle", "ready", "atlas", "process", """{"command":"run-agent"}"""),
        ["mira"] = new("mira", "Mira", "Product Designer", "designer", "idle", "ready", "atlas"),
    };
    private readonly Dictionary<string, PaperclipRun> _runs = [];
    private int _counter;

    public string? FailWith { get; set; }
    public Dictionary<string, FakeIssue> Issues { get; } = [];
    public List<string> Controls { get; } = [];
    public List<PaperclipHire> Hires { get; } = [];
    public Dictionary<string, string> Instructions { get; } = [];
    public Dictionary<string, string> Capabilities { get; } = [];
    public bool RequireApproval { get; set; }

    private static readonly string[] InstructionEngines = ["claude_local", "codex_local", "gemini_local"];

    public Task<IReadOnlyList<PaperclipEngine>> GetEnginesAsync(PaperclipConnection c, CancellationToken ct)
    {
        Check();
        return Task.FromResult<IReadOnlyList<PaperclipEngine>>(
            new[] { "claude_local", "codex_local", "gemini_local", "process", "http", "headless" }.Select(t => new PaperclipEngine(t, InstructionEngines.Contains(t))).ToList());
    }

    public Task<PaperclipHireResult> HireAsync(PaperclipConnection c, string companyId, PaperclipHire hire, CancellationToken ct)
    {
        Check();
        lock (_gate)
        {
            Hires.Add(hire);
            var id = hire.Name.ToLowerInvariant();
            var status = RequireApproval ? "pending_approval" : "idle";
            _agents[id] = new PaperclipAgent(id, hire.Name, hire.Title, "general", status, RequireApproval ? "pending_approval" : "ready",
                hire.ReportsTo, hire.AdapterType, hire.AdapterConfigJson);
            Capabilities[id] = hire.Capabilities;
            return Task.FromResult(new PaperclipHireResult(id, status, RequireApproval ? "approval-1" : null));
        }
    }

    public Task<PaperclipInstructions> GetInstructionsAsync(PaperclipConnection c, string agentId, CancellationToken ct)
    {
        Check();
        lock (_gate)
            return Task.FromResult(InstructionEngines.Contains(_agents[agentId].AdapterType)
                ? new PaperclipInstructions(Instructions.GetValueOrDefault(agentId, "You are an agent in a Paperclip company."), true)
                : new PaperclipInstructions(null, false));
    }

    public Task<bool> SetInstructionsAsync(PaperclipConnection c, string agentId, string text, CancellationToken ct)
    {
        Check();
        lock (_gate)
        {
            if (!InstructionEngines.Contains(_agents[agentId].AdapterType)) return Task.FromResult(false);
            Instructions[agentId] = text;
            return Task.FromResult(true);
        }
    }

    public Task SetCapabilitiesAsync(PaperclipConnection c, string agentId, string capabilities, CancellationToken ct)
    {
        Check();
        lock (_gate) Capabilities[agentId] = capabilities;
        return Task.CompletedTask;
    }

    public Task<string?> GetCapabilitiesAsync(PaperclipConnection c, string agentId, CancellationToken ct)
    {
        Check();
        lock (_gate) return Task.FromResult(Capabilities.GetValueOrDefault(agentId));
    }

    public void StartRun(string agentId, string identifier, string title)
    {
        lock (_gate)
        {
            var issue = NewIssue(agentId, title, [], identifier);
            _runs[agentId] = new PaperclipRun(agentId, issue.Id);
            _agents[agentId] = _agents[agentId] with { Status = "running" };
        }
    }

    public void FinishRun(string agentId)
    {
        lock (_gate)
        {
            _runs.Remove(agentId);
            _agents[agentId] = _agents[agentId] with { Status = "idle" };
        }
    }

    public void SetStatus(string agentId, string status)
    {
        lock (_gate) _agents[agentId] = _agents[agentId] with { Status = status };
    }

    /// <summary>A board member approves the hire in Paperclip.</summary>
    public void Approve(string agentId)
    {
        lock (_gate) _agents[agentId] = _agents[agentId] with { Status = "idle", LifecycleState = "ready" };
    }

    public void Hire(string id, string name, string title)
    {
        lock (_gate) _agents[id] = new PaperclipAgent(id, name, title, "engineer", "idle", "ready", "atlas", "claude_local", "{}");
    }

    public void AgentReplies(string issueId, string body)
    {
        lock (_gate) Issues[issueId].Comments.Add(new PaperclipComment($"c{++_counter}", body, true, DateTimeOffset.UtcNow.AddSeconds(_counter)));
    }

    private void Check()
    {
        if (FailWith is not null) throw new AgentUnavailableException(FailWith);
    }

    private FakeIssue NewIssue(string agentId, string title, Dictionary<string, string> labels, string? identifier = null, string? description = null)
    {
        var issue = new FakeIssue
        {
            Id = $"issue-{++_counter}", Identifier = identifier ?? $"BAR-{_counter}", AgentId = agentId, Title = title, Labels = labels,
            Description = description,
        };
        Issues[issue.Id] = issue;
        return issue;
    }

    private static PaperclipIssue ToIssue(FakeIssue i) => new(i.Id, i.Identifier, i.Title, i.AgentId);

    public Task<IReadOnlyList<PaperclipCompany>> GetCompaniesAsync(PaperclipConnection c, CancellationToken ct)
    {
        Check();
        return Task.FromResult<IReadOnlyList<PaperclipCompany>>([new("co-1", "Barmageyat AI Studio")]);
    }

    public Task<IReadOnlyList<PaperclipAgent>> GetAgentsAsync(PaperclipConnection c, string companyId, CancellationToken ct)
    {
        Check();
        lock (_gate) return Task.FromResult<IReadOnlyList<PaperclipAgent>>(_agents.Values.ToList());
    }

    public Task<IReadOnlyList<PaperclipRun>> GetLiveRunsAsync(PaperclipConnection c, string companyId, CancellationToken ct)
    {
        Check();
        lock (_gate) return Task.FromResult<IReadOnlyList<PaperclipRun>>(_runs.Values.ToList());
    }

    public Task<PaperclipIssue> GetIssueAsync(PaperclipConnection c, string issueId, CancellationToken ct)
    {
        Check();
        lock (_gate) return Task.FromResult(ToIssue(Issues[issueId]));
    }

    public Task<PaperclipIssue?> FindIssueAsync(PaperclipConnection c, string companyId, string agentId, string labelQuery, CancellationToken ct)
    {
        Check();
        var parts = labelQuery.Split('=', 2);
        lock (_gate)
            return Task.FromResult(Issues.Values
                .Where(i => i.AgentId == agentId && i.Labels.TryGetValue(parts[0], out var v) && v == parts[1])
                .Select(i => (PaperclipIssue?)ToIssue(i)).FirstOrDefault());
    }

    public Task<PaperclipIssue> CreateIssueAsync(PaperclipConnection c, string companyId, string agentId, string title,
        string? description, IReadOnlyDictionary<string, string>? labels, CancellationToken ct)
    {
        Check();
        lock (_gate)
        {
            // Like Paperclip: a new ticket with the same title as an open one is taken as the same request.
            if (Issues.Values.FirstOrDefault(i => i.Title == title) is { } existing) return Task.FromResult(ToIssue(existing));
            return Task.FromResult(ToIssue(NewIssue(agentId, title, labels?.ToDictionary() ?? [], description: description)));
        }
    }

    public Task<IReadOnlyList<PaperclipComment>> GetCommentsAsync(PaperclipConnection c, string issueId, CancellationToken ct)
    {
        Check();
        // Newest first, like Paperclip
        lock (_gate) return Task.FromResult<IReadOnlyList<PaperclipComment>>(Issues[issueId].Comments.OrderByDescending(x => x.CreatedAt).ToList());
    }

    public Task AddCommentAsync(PaperclipConnection c, string issueId, string body, CancellationToken ct)
    {
        Check();
        lock (_gate) Issues[issueId].Comments.Add(new PaperclipComment($"c{++_counter}", body, false, DateTimeOffset.UtcNow.AddSeconds(_counter)));
        return Task.CompletedTask;
    }

    public Task PauseAsync(PaperclipConnection c, string agentId, CancellationToken ct)
    {
        Check();
        lock (_gate)
        {
            Controls.Add($"pause:{agentId}");
            _agents[agentId] = _agents[agentId] with { Status = "paused" };
        }
        return Task.CompletedTask;
    }

    public Task ResumeAsync(PaperclipConnection c, string agentId, CancellationToken ct)
    {
        Check();
        lock (_gate)
        {
            Controls.Add($"resume:{agentId}");
            _agents[agentId] = _agents[agentId] with { Status = "idle" };
        }
        return Task.CompletedTask;
    }
}
