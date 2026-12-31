using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using QRCoder;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var dir = cfg["data"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StageBraid");
Directory.CreateDirectory(dir);
var store = new Store(Path.Combine(dir, "show.db"));
store.Put("version", "1");
var uid = store.Get("uid") ?? Guid.NewGuid().ToString();
store.Put("uid", uid);
var ids = new[] { "atem", "vmix", "easy", "free" };
// The hosted preview must never load production connections.
var previewHost = cfg.GetValue("simulatorPreview",false)
    ? Environment.GetEnvironmentVariable("CODEX_PREVIEW_HOST") ?? throw new InvalidOperationException("Missing preview hostname")
    : null;
var configFile = Path.Combine(dir, "devices.json");
var real = previewHost == null && File.Exists(configFile) ? Endpoint.Parse(File.ReadAllText(configFile)) : new();
var demo = real.Count == 0;
// A dashboard override belongs to the ATEM configuration it was saved against.
if (!demo)
{
    var configured = real.GetValueOrDefault("atem")?.Host ?? "";
    if (store.Get("configuredAtem") is string previous && previous != configured)
        store.Delete("atemHost");
    store.Put("configuredAtem", configured);
}
IMediaAdapter Make(string id)
{
    if (demo) return new Simulator(id);
    if (id == "atem" && !real.ContainsKey(id)) return new AtemMiniAdapter(new(store.Get("atemHost") ?? ""));
    if (!real.TryGetValue(id, out var ep)) return new Unconfigured(id);
    return id switch
    {
        "vmix" => new VmixAdapter(ep),
        "easy" => new EasyAdapter(ep, uid),
        "free" => new FreeAdapter(ep),
        _ => AtemProvider.Make(ep, store.Get("atemHost"))
    };
}
var devices = ids.ToDictionary(id => id, Make);
var hub = new Hub(devices, demo, store, real);
var lan = cfg["lan"] != null || cfg.GetValue("tls", false);
var ip = IPAddress.Parse(cfg["lan"] ?? "127.0.0.1");
if (cfg["lan"] != null && !Private(ip)) throw new Exception("Use a private IPv4 interface");
var port = cfg.GetValue("port", lan ? 8443 : 5080);
var keepLocal = cfg["lan"] != null && previewHost == null && cfg.GetValue("keepLocal", false);
var url = $"{(lan ? "https" : "http")}://{ip}:{port}";
builder.WebHost.ConfigureKestrel(server =>
{
    server.Limits.MaxRequestBodySize = 65536;
    if (keepLocal) server.Listen(IPAddress.Loopback, 5080);
    server.Listen(previewHost == null ? ip : IPAddress.Any, port, o => { if (lan) o.UseHttps(Certificates.Create(dir, ip)); });
});
var app = builder.Build();
var code = "";
long expiry = 0;
var attempts = 0;
void PairCode()
{
    code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
    expiry = Environment.TickCount64 + 300000; attempts = 0;
    Console.WriteLine($"Pairing code {code} (5 minutes)");
    File.WriteAllText(Path.Combine(dir, "pair.txt"), code);
}
if (lan)
{
    PairCode();
    using var data = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.Q);
    File.WriteAllBytes(Path.Combine(dir, "pair.png"), new PngByteQRCode(data).GetGraphic(8));
}
Console.WriteLine($"{url} · {(demo ? "Simulator" : "LIVE")} · {dir}");
bool Desktop(HttpContext ctx) => keepLocal && !ctx.Request.IsHttps &&
    IPAddress.Loopback.Equals(ctx.Connection.LocalIpAddress) &&
    IPAddress.Loopback.Equals(ctx.Connection.RemoteIpAddress);
string Session(HttpContext ctx) => lan && !Desktop(ctx) ? ctx.Request.Cookies["oms"] ?? "" : "local";
app.Use(async (ctx, next) =>
{
    var req = ctx.Request;
    var host = Desktop(ctx) ? "127.0.0.1" : ip.ToString();
    if (lan && !Private(ctx.Connection.RemoteIpAddress!) && !IPAddress.IsLoopback(ctx.Connection.RemoteIpAddress!) || req.Host.Host != host && req.Host.Host != "localhost" && req.Host.Host != previewHost && !(previewHost != null && IPAddress.TryParse(req.Host.Host, out var address) && Private(address)))
    {
        ctx.Response.StatusCode = 403; return;
    }
    if (req.Headers.Origin.Count > 0 && req.Headers.Origin != $"{req.Scheme}://{req.Host}" && !(previewHost != null && req.Headers.Origin == $"https://{previewHost}")) { ctx.Response.StatusCode = 403; return; }
    if (previewHost == null) ctx.Response.Headers["X-Frame-Options"] = "DENY";
    if (req.Path.StartsWithSegments("/ws") || req.Path.StartsWithSegments("/api") && req.Path != "/api/v1/pair")
    {
        if (lan && !Desktop(ctx) && store.Get("tablet:" + Session(ctx)) == null) { ctx.Response.StatusCode = 401; return; }
    }
    await next();
});
app.UseDefaultFiles(); app.UseStaticFiles(); app.UseWebSockets();
app.MapPost("/api/v1/pair", (HttpContext ctx, JsonObject body) =>
{
    lock (store)
    {
        if (!lan || Desktop(ctx) || attempts++ >= 8 || Environment.TickCount64 > expiry || body["code"]?.ToString() != code) return Results.Unauthorized();
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        store.Put("tablet:" + key, JsonSerializer.Serialize(new { name = body["name"]?.ToString() ?? "Tablet", date = DateTime.UtcNow }));
        ctx.Response.Cookies.Append("oms", key, new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, MaxAge = TimeSpan.FromDays(365) });
        PairCode(); return Results.Ok();
    }
});
app.MapGet("/api/v1/health", () => new { demo });
if (!demo && OperatingSystem.IsWindows())
{
    var motion = new MotionPreviews(devices, real, store, app.Lifetime.ApplicationStopping);
    app.MapGet("/api/v1/video", motion.Settings);
    app.MapGet("/api/v1/mini", (Func<HttpContext,Task<object>>)(ctx => motion.Mini(!lan || Desktop(ctx))));
    app.MapPut("/api/v1/video/{appId}/{id}", async (HttpContext ctx, string appId, string id, JsonObject body) =>
        hub.CanEdit(Session(ctx)) ? await motion.Save(appId, id, body, !lan || Desktop(ctx)) : Results.StatusCode(403));
    app.MapGet("/ws/video/{appId}/{id}", (HttpContext ctx, string appId, string id) =>
        motion.Watch(ctx, appId, id, () => !lan || Desktop(ctx) || store.Get("tablet:" + Session(ctx)) != null));
}
if (OperatingSystem.IsWindows() && devices["vmix"] is VmixAdapter mixer && real["vmix"].IsLocal())
{
    var previews = new InputPreviews(mixer, dir);
    app.MapGet("/api/v1/vmix/preview/{key:guid}", (Guid key, HttpContext ctx) => previews.Get(key, ctx));
}
app.MapGet("/api/v1/devices", () => devices.Values.Select(d => d.State));
app.MapGet("/api/v1/controls", () => devices.ToDictionary(k => k.Key, k => k.Value.State.Controls));
app.MapGet("/api/v1/profiles", () => store.List("profile:"));
app.MapPut("/api/v1/profiles/{id}", (string id, HttpContext ctx, JsonObject data) =>
{
    if (!hub.CanEdit(Session(ctx))) return Results.StatusCode(403);
    if (id.Length > 64 || data["panels"] is not JsonArray panels || panels.Count is < 1 or > 4) return Results.BadRequest();
    store.Put("profile:" + id, data.ToJsonString()); return Results.Ok();
});
app.Map("/ws/v1", async ctx =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    await hub.Handle(socket, Session(ctx), ctx.RequestAborted);
});
var video = new VideoProxy();
app.MapGet("/api/v1/ndi/sources", video.Sources);
app.MapPost("/api/v1/ndi/offer", async (HttpContext ctx, JsonObject offer) => hub.CanEdit(Session(ctx)) ? await video.Offer(offer) : Results.StatusCode(403));
_ = hub.Start(app.Lifetime.ApplicationStopping);
if (lan) _ = Task.Run(async () =>
{
    while (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
    {
        lock (store)
        {
            var reset = Path.Combine(dir, "pair.request");
            if (File.Exists(reset)) { File.Delete(reset); PairCode(); }
            var revoke = Path.Combine(dir, "revoke.request");
            if (File.Exists(revoke))
            {
                File.Delete(revoke);
                foreach (var key in store.List("tablet:").Keys) { store.Delete("tablet:" + key); hub.Revoke(key); }
                PairCode();
            }
        }
        await Task.Delay(500);
    }
});
app.Run();
static bool Private(IPAddress address) => address.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _];
public class Unconfigured(string id) : Adapter(id, [])
{
    protected override Task Connect(CancellationToken ct) => Task.Delay(-1, ct);
    protected override Task Send(Command c, CancellationToken ct) => throw new NotSupportedException();
}
