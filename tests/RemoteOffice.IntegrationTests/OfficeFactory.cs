using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using RemoteOffice.Connectors.Agents;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Infrastructure.Persistence;

namespace RemoteOffice.IntegrationTests;

/// <summary>
/// Runs the real API in memory with its own SQLite database and the demo office.
/// One factory per test keeps presence, knocks and cooldowns independent between tests.
/// </summary>
public sealed class OfficeFactory : WebApplicationFactory<Program>
{
    public const string WebhookSecret = "test-unifyri-webhook-secret";
    /// <summary>ReachFits stand-in for AI colleagues.</summary>
    public FakeAgentClient Agents { get; } = new();
    /// <summary>Paperclip stand-in: a company of AI agents.</summary>
    public FakePaperclipClient Paperclip { get; } = new();
    /// <summary>Push services stand-in: what notifications would be sent.</summary>
    public FakePushSender Push { get; } = new();

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ro-tests-" + Guid.NewGuid().ToString("N"));
    private readonly IReadOnlyDictionary<string, string?> _settings;

    /// <param name="settings">Settings on top of the defaults, e.g. to turn the demo off and set up a real company.</param>
    public OfficeFactory(IReadOnlyDictionary<string, string?>? settings = null) => _settings = settings ?? new Dictionary<string, string?>();

    /// <summary>This test's own temporary folder (database, uploads).</summary>
    public string Folder => _dir;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_dir);
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={Path.Combine(_dir, "office.db")}");
        builder.UseSetting("Auth:DevLoginEnabled", "true");
        builder.UseSetting("Auth:DevSigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("LiveKit:ApiSecret", "integration-test-livekit-secret-0123456789");
        builder.UseSetting("Seed:Demo", "true");
        builder.UseSetting("Presence:TickSeconds", "1");
        builder.UseSetting("Assets:RootPath", Path.Combine(_dir, "uploads"));
        builder.UseSetting("Connectors:Unifyri:WebhookSecret", WebhookSecret);
        builder.UseSetting("Agents:PollSeconds", "1");
        builder.UseSetting("Paperclip:PollSeconds", "1");
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAgentClient>(Agents);
            services.AddSingleton<IPaperclipClient>(Paperclip);
            services.AddSingleton<RemoteOffice.Api.Push.IPushSender>(Push);
        });
    }

    public async Task<Person> LoginAsync(string email)
    {
        var http = CreateClient();
        var res = await http.PostAsJsonAsync("/api/auth/dev-login", new { email });
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<LoginResponse>(Json);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
        return new Person(this, body.User, body.Token, http);
    }

    /// <summary>Signs in and connects to the live hub, like a browser tab.</summary>
    public async Task<Person> ConnectAsync(string email)
    {
        var person = await LoginAsync(email);
        await person.ConnectAsync();
        return person;
    }

    public HubConnection NewHub(string? token) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(Server.BaseAddress, "/hubs/office"), o =>
            {
                o.HttpMessageHandlerFactory = _ => Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                if (token is not null) o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

    public async Task WithDbAsync(Func<AppDbContext, Task> work)
    {
        await using var scope = Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>A signed-in member with an HTTP client and (optionally) a live connection that records every event.</summary>
public sealed class Person(OfficeFactory factory, MemberDto user, string token, HttpClient http) : IAsyncDisposable
{
    private readonly Channel<(string Name, JsonElement Payload)> _events = Channel.CreateUnbounded<(string, JsonElement)>();
    private readonly List<(string Name, JsonElement Payload)> _seen = new();

    public MemberDto User { get; } = user;
    public Guid Id => User.Id;
    public string Token { get; } = token;
    public HttpClient Http { get; } = http;
    public HubConnection? Hub { get; private set; }

    private static readonly string[] Events =
    [
        "PresenceChanged", "KnockReceived", "KnockWaiting", "KnockAnswered", "KnockClosed", "CallReady", "RoomOccupancyChanged", "MessageCreated",
        "DoorBadge", "DoorKnock", "BrandingChanged", "GatheringInvite", "AgentStatusChanged",
    ];

    public async Task ConnectAsync()
    {
        Hub = factory.NewHub(Token);
        foreach (var name in Events)
            Hub.On<JsonElement>(name, payload => _events.Writer.TryWrite((name, payload)));
        Hub.On<Guid, Guid, string>("GatheringDeclined", (g, u, n) =>
            _events.Writer.TryWrite(("GatheringDeclined", JsonSerializer.SerializeToElement(new { gatheringId = g, userId = u, name = n }))));
        Hub.On("OfficeChanged", () => _events.Writer.TryWrite(("OfficeChanged", JsonSerializer.SerializeToElement(new { }))));
        Hub.On<Guid, int>("RoomDecorChanged", (room, version) =>
            _events.Writer.TryWrite(("RoomDecorChanged", JsonSerializer.SerializeToElement(new { roomId = room, version }))));
        await Hub.StartAsync();
    }

    /// <summary>Waits for an event (seen earlier or arriving within the timeout) that matches.</summary>
    public async Task<JsonElement> WaitForAsync(string name, Func<JsonElement, bool>? match = null, int timeoutMs = 8000)
    {
        match ??= _ => true;
        var hit = _seen.FirstOrDefault(e => e.Name == name && match(e.Payload));
        if (hit.Name is not null)
        {
            _seen.Remove(hit);
            return hit.Payload;
        }
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            while (true)
            {
                var e = await _events.Reader.ReadAsync(cts.Token);
                if (e.Name == name && match(e.Payload)) return e.Payload;
                _seen.Add(e);
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"{User.DisplayName} never received {name}. Seen: {string.Join(", ", _seen.Select(s => s.Name))}");
        }
    }

    /// <summary>True if no matching event arrives within the wait.</summary>
    public async Task<bool> NeverGetsAsync(string name, Func<JsonElement, bool>? match = null, int waitMs = 1500)
    {
        try
        {
            await WaitForAsync(name, match, waitMs);
            return false;
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    public Task<T> InvokeAsync<T>(string method, params object?[] args) => Hub!.InvokeCoreAsync<T>(method, args);
    public Task InvokeAsync(string method, params object?[] args) => Hub!.InvokeCoreAsync(method, args);

    public async ValueTask DisposeAsync()
    {
        if (Hub is not null) await Hub.DisposeAsync();
        Http.Dispose();
    }
}

public static class JsonExtensions
{
    public static string Str(this JsonElement e, string name) => e.GetProperty(name).ToString();
    public static Guid Id(this JsonElement e, string name) => e.GetProperty(name).GetGuid();
}
