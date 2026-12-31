using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;

// Keep video off the control socket. Each viewer reads the most recent frame,
// never an accumulated queue. One helper per app or receiver per NDI source.
internal sealed class MotionPreviews(Dictionary<string, IMediaAdapter> devices,
    Dictionary<string, Endpoint> endpoints, Store store, CancellationToken stopping)
{
    sealed class Feed
    {
        public readonly CancellationTokenSource Stop = new();
        public readonly ConcurrentDictionary<string, byte[]> Frames = new();
        public int Viewers;
        public void Publish(string key, byte[] bytes)
        {
            if (bytes.Length == 0) Frames.TryRemove(key, out _);
            else if (!Frames.TryGetValue(key, out var last) || !bytes.AsSpan().SequenceEqual(last))
                Frames[key] = bytes;
        }
    }
    readonly Dictionary<string, Feed> feeds = [];
    readonly ConcurrentDictionary<string,string> routes = new(store.List("video:")
        .ToDictionary(kv => kv.Key, kv => kv.Value!.ToString()));
    readonly string helper = Path.Combine(AppContext.BaseDirectory, "Capture", "OneManShow.Capture.exe");
    bool Local(string app) => app is "easy" or "vmix" && File.Exists(helper) &&
        endpoints.TryGetValue(app, out var ep) && (ep.Host is "127.0.0.1" or "::1" ||
        string.Equals(ep.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(ep.Host, Environment.MachineName, StringComparison.OrdinalIgnoreCase));
    bool Valid(string app, string id) => (app == "mini" && id is "program" or "monitor" or "1" or "2" or "3" or "4") ||
        devices.TryGetValue(app, out var device) &&
        device.State.Status == "Connected" && (app is "vmix" or "atem"
            ? device.State.Inputs?.Any(i => i.Id == id) == true : id == app);
    public object Settings() => new { routes, ndi = Ndi.Available, sources = Ndi.Sources(),
        local = devices.Keys.Where(Local).ToArray() };
    readonly SemaphoreSlim scan = new(1);
    async Task<Dictionary<string,string>> UsbDevices()
    {
        if (!File.Exists(helper)) return [];
        await scan.WaitAsync();
        try
        {
            using var p = Process.Start(new ProcessStartInfo(helper, "devices")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            })!;
            var result = p.StandardOutput.ReadToEndAsync();
            if (!await Task.Run(() => p.WaitForExit(5000))) { p.Kill(); return []; }
            if (p.ExitCode != 0) return [];
            return JsonSerializer.Deserialize<Dictionary<string,string>>(await result) ?? [];
        }
        finally { scan.Release(); }
    }
    public async Task<object> Mini(bool desktop) => new {
        routes = routes.Where(k => k.Key.StartsWith("mini:")).ToDictionary(),
        cameras = desktop ? await UsbDevices() : new Dictionary<string,string>(),
        desktop, sources = Ndi.Sources(), vmix = devices["vmix"].State.Inputs ?? []
    };
    public async Task<IResult> Save(string app, string id, JsonObject body, bool desktop)
    {
        if (!Valid(app, id) || body["source"] is not JsonValue value ||
            !value.TryGetValue<string>(out var source)) return Results.BadRequest();
        if (source.StartsWith("usb:"))
        {
            if (app != "mini" || !desktop || !(await UsbDevices()).ContainsKey(source)) return Results.BadRequest();
        }
        else if (source.StartsWith("vmix:"))
        {
            if (app != "mini" || !Valid("vmix",source[5..])) return Results.BadRequest();
        }
        else if (source != "" && source != "off" && !Ndi.Sources().Contains(source)) return Results.BadRequest();
        var route = app + ":" + id;
        lock (feeds)
        {
            store.Put("video:" + route, JsonSerializer.Serialize(source));
            routes[route] = source;
        }
        return Results.Ok();
    }
    Feed Subscribe(string group, string app, string source)
    {
        lock (feeds)
        {
            if (!feeds.TryGetValue(group, out var feed))
            {
                feed = feeds[group] = new();
                _ = Task.Run(async () =>
                {
                    using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping, feed.Stop.Token);
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            // Native receive and pipe reads block. Reserve their own threads
                            // so control messages and tablet heartbeats stay responsive.
                            await Task.Factory.StartNew(() =>
                            {
                                if (source == "" || source.StartsWith("usb:")) LocalFrames(feed, app, source, stop.Token);
                                else ReceiveNdi(feed, source, stop.Token);
                            }, stop.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                        }
                        catch (Exception e)
                        {
                            if (stop.IsCancellationRequested) break;
                            if (e is not EndOfStreamException) Console.WriteLine($"Video {app}: {e.Message}");
                        }
                        finally { feed.Frames.Clear(); }
                        await Task.Delay(2500, stop.Token);
                    }
                });
            }
            feed.Viewers++;
            return feed;
        }
    }
    static void ReceiveNdi(Feed feed, string source, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return;
        var receiver = Ndi.Open(source);
        if (receiver == 0) return;
        try
        {
            var last = Environment.TickCount64;
            while (!ct.IsCancellationRequested && Environment.TickCount64 - last < 5000)
                if (Ndi.Read(receiver) is { } frame)
                {
                    last = Environment.TickCount64;
                    feed.Publish("ndi", frame);
                }
        }
        finally { Ndi.NDIlib_recv_destroy(receiver); }
    }
    void LocalFrames(Feed feed, string app, string source, CancellationToken ct)
    {
        bool usb = source.StartsWith("usb:");
        var inputs = usb ? null : devices[app].State.Inputs;
        var names = inputs?.ToDictionary(i => i.Id, i => i.Name) ?? [];
        if (usb) names["source"] = source;
        if (inputs?.All(i => i.Kind == "Image") == true) names["$stills"] = "";
        using var process = Process.Start(new ProcessStartInfo(helper, usb ? "usb" : app)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true,
            UseShellExecute = false, CreateNoWindow = true
        })!;
        try
        {
            process.StandardInput.WriteLine(JsonSerializer.Serialize(names));
            process.StandardInput.Flush();
            using var registration = ct.Register(() => { try { process.Kill(); } catch (InvalidOperationException) {} });
            using var reader = new BinaryReader(process.StandardOutput.BaseStream);
            while (!ct.IsCancellationRequested && !process.HasExited && (usb || devices[app].State.Inputs == inputs))
            {
                var key = reader.ReadString();
                var size = reader.ReadInt32();
                if (size is < 0 or > 4194304) break;
                var data = reader.ReadBytes(size);
                if (data.Length != size) break;
                feed.Publish(key, data);
            }
        }
        finally { if (!process.HasExited) process.Kill(); }
    }
    public async Task Watch(HttpContext ctx, string app, string id, Func<bool> authorized)
    {
        if (!ctx.WebSockets.IsWebSocketRequest || !Valid(app, id)) { ctx.Response.StatusCode = 404; return; }
        var routeKey = app + ":" + id;
        var mapping = routes.GetValueOrDefault(routeKey, "");
        if (app == "mini" && mapping.StartsWith("vmix:")) { app = "vmix"; id = mapping[5..]; }
        string Route() => routes.GetValueOrDefault(app + ":" + id, "");
        var source = Route();
        using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
        if (source == "off" || !Valid(app,id) || (source == "" && !Local(app)))
        {
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "No source", ctx.RequestAborted);
            return;
        }
        string group = source == "" ? app : "ndi:" + source;
        var feed = Subscribe(group, app, source);
        var key = source == "" ? id : source.StartsWith("usb:") ? "usb" : "ndi";
        using var life = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, stopping);
        var ct = life.Token;
        try
        {
            long nextCheck = 0;
            byte[]? last = null;
            var closed = socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), ct);
            while (!closed.IsCompleted && !ct.IsCancellationRequested && Valid(app, id) && Route() == source &&
                routes.GetValueOrDefault(routeKey, "") == mapping)
            {
                if (feed.Frames.TryGetValue(key, out var current))
                {
                    if (current != last)
                    {
                        await socket.SendAsync(current, WebSocketMessageType.Binary, true, ct);
                        last = current;
                    }
                }
                else if (last != null)
                {
                    await socket.SendAsync(Array.Empty<byte>(), WebSocketMessageType.Binary, true, ct);
                    last = null;
                }
                await Task.Delay(14, ct);
                if (Environment.TickCount64 >= nextCheck)
                {
                    if (!authorized()) break;
                    nextCheck = Environment.TickCount64 + 1500;
                }
            }
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Source changed", ct);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException) { }
        finally
        {
            life.Cancel();
            lock (feeds) if (--feed.Viewers == 0) { feeds.Remove(group); feed.Stop.Cancel(); }
        }
    }
}
