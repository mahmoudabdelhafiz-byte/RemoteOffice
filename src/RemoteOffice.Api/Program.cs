using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using RemoteOffice.Api;
using RemoteOffice.Api.Auth;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Infrastructure;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Infrastructure.Storage;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddInfrastructure(config);
builder.Services.AddConnectors(config);
builder.Services.AddRealtime(config);
// Keys that encrypt saved secrets (AI colleague and Paperclip keys). Keep them in a folder that survives redeploys,
// or every saved key becomes unreadable after the container is replaced.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("unifyri-office");
if (config["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
builder.Services.Configure<RemoteOffice.Api.Paperclip.PaperclipOptions>(config.GetSection(RemoteOffice.Api.Paperclip.PaperclipOptions.Section));
builder.Services.AddSingleton<RemoteOffice.Api.Paperclip.PaperclipSync>();
builder.Services.AddSingleton<RemoteOffice.Api.Push.PushKeyStore>();
builder.Services.AddSingleton<RemoteOffice.Api.Push.IPushSender, RemoteOffice.Api.Push.WebPushSender>();
builder.Services.AddHostedService<RemoteOffice.Api.Push.PushDeliveryService>();
builder.Services.AddHostedService<RemoteOffice.Api.Paperclip.PaperclipPollingService>();
builder.Services.AddScoped<IWebhookSubscriptionSource, WebhookSubscriptionSource>();
builder.Services.AddOfficeAuth(config);
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

var signalR = builder.Services.AddSignalR(o => o.MaximumReceiveMessageSize = 64 * 1024)
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
// With more than one server instance, Redis keeps SignalR groups in sync across them.
if (config.GetConnectionString("Redis") is { Length: > 0 } redis)
    signalR.AddStackExchangeRedis(redis, o => o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("unifyri-office"));

var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var bootstrap = config.GetSection("Bootstrap");
    var first = string.IsNullOrWhiteSpace(bootstrap["CompanyName"]) || string.IsNullOrWhiteSpace(bootstrap["AdminEmail"])
        ? null
        : new FirstCompany(bootstrap["CompanyName"]!, bootstrap["AdminEmail"]!, bootstrap["AdminName"] ?? bootstrap["AdminEmail"]!, bootstrap["TimeZone"]);
    await DbInitializer.InitializeAsync(db, config.GetValue<bool>("Seed:Demo"), app.Logger, first);
}

app.UseExceptionHandler();
app.UseCors();

var assets = app.Services.GetRequiredService<IOptions<AssetStorageOptions>>().Value;
Directory.CreateDirectory(Path.GetFullPath(assets.RootPath));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.GetFullPath(assets.RootPath)),
    RequestPath = assets.PublicBaseUrl,
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapOfficeEndpoints();
app.MapDecorEndpoints();
app.MapAdminEndpoints();
app.MapAgentEndpoints();
app.MapPaperclipEndpoints();
app.MapMemberEndpoints();
app.MapPushEndpoints();
app.MapPublicApiEndpoints();
app.MapIncomingWebhookEndpoints();
app.MapHub<OfficeHub>("/hubs/office");

app.Run();

public partial class Program;
