using System.Net.WebSockets;
using System.Threading.Channels;
using System.Text.Json;
using System.Text.Json.Nodes;

public class Hub(Dictionary<string, IMediaAdapter> devices, bool demo, Store store,
    IReadOnlyDictionary<string, Endpoint>? endpoints = null)
{
    object Destination(string id)
    {
        var ep = endpoints?.GetValueOrDefault(id) ?? new Endpoint();
        if (devices[id] is AtemMiniAdapter mini) ep = ep with { Host = mini.Host };
        return new { ep.Host, port = ep.Port == 0 ? Endpoint.DefaultPort(id) : ep.Port, local = ep.IsLocal() };
    }
    readonly Dictionary<string, bool> startup = devices
        .Where(kv => !demo && kv.Value is not (Unconfigured or AtemMiniAdapter { Host: "" }))
        .ToDictionary(kv => kv.Key, kv => store.Get("startup:" + kv.Key) != "off");
    readonly Dictionary<string, DeviceSession> sessions = [];
    void Connections(Peer peer) => peer.Push(new {
        type = "connections", startup,
        destinations = startup.Keys.ToDictionary(id => id, Destination),
        atemHost = (devices.GetValueOrDefault("atem") as AtemMiniAdapter)?.Host,
        loaded = sessions.Where(kv => kv.Value.Loaded && startup.ContainsKey(kv.Key)).Select(kv => kv.Key).ToArray()
    });
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    class Peer(WebSocket socket, string key)
    {
        public readonly string Key = key;
        public readonly WebSocket Socket = socket;
        public readonly Channel<byte[]> Out = Channel.CreateBounded<byte[]>(128);
        public long Beat = Environment.TickCount64;
        public void Push(object message)
        {
            if (!Out.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(message, Json))) Socket.Abort();
        }
    }
    readonly object gate = new();
    readonly List<Peer> peers = [];
    readonly HashSet<string> seen = [];
    readonly Queue<string> recent = [];
    Peer? owner;
    CancellationTokenSource lease = new();
    long revision;
    bool initialized;
    void Assign(Peer? peer)
    {
        lease.Cancel(); lease.Dispose(); lease = new();
        owner = peer;
        if (peer != null) peer.Beat = Environment.TickCount64;
        foreach (var p in peers) p.Push(new { type = "role", active = p == owner, available = owner == null });
    }
    public void Revoke(string key)
    {
        lock (gate) foreach (var p in peers.Where(p => p.Key == key).ToArray())
        {
            if (p == owner) Assign(null);
            p.Socket.Abort();
        }
    }
    public bool CanEdit(string key) { lock (gate) return owner?.Key == key; }
    public async Task Start(CancellationToken token)
    {
        foreach (var d in devices.Values)
        {
            d.Changed += s =>
            {
                lock (gate)
                {
                    ++revision;
                    foreach (var p in peers) p.Push(new { type = "delta", revision, device = s });
                }
            };
            var id = d.State.Id;
            if (demo) _ = Task.Run(() => d.Run(token), token);
            else if (startup.TryGetValue(id, out var enabled) || d is AtemMiniAdapter)
            {
                var session = sessions[id] = new DeviceSession(d);
                if (enabled) session.Reconnect();
                _ = Task.Run(() => session.Run(token), token);
            }
        }
        while (!token.IsCancellationRequested)
        {
            await Task.Delay(300, token);
            lock (gate) if (owner != null && Environment.TickCount64 - owner.Beat > 3000) Assign(null);
        }
    }
    public async Task Handle(WebSocket socket, string key, CancellationToken ct)
    {
        Peer p = new(socket, key);
        lock (gate)
        {
            peers.Add(p);
            p.Push(new { type = "snapshot", demo, revision, devices = devices.Values.Select(d => d.State).ToArray() });
            if (!demo) Connections(p);
            if (!initialized || owner == null && peers.Count == 1) { initialized = true; Assign(p); }
            else p.Push(new { type = "role", active = false, available = owner == null });
        }
        using var life = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sender = Task.Run(async () =>
        {
            try { await foreach (var b in p.Out.Reader.ReadAllAsync(life.Token)) await socket.SendAsync(b, WebSocketMessageType.Text, true, life.Token); }
            finally { life.Cancel(); }
        });
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                string json = await Wire.Read(socket, life.Token);
                var msg = JsonNode.Parse(json)!;
                var type = msg["type"]?.ToString();
                lock (gate)
                {
                    if (type == "ping") { p.Beat = Environment.TickCount64; p.Push(new { type = "pong" }); continue; }
                    if (type == "take") { Assign(p); continue; }
                    if (p != owner) { p.Push(new { type = "error", error = "Read-only session" }); continue; }
                    var c = JsonSerializer.Deserialize<Command>(json, Json)!;
                    if (type != "command" || string.IsNullOrEmpty(c.Id) || !devices.TryGetValue(c.Device, out var adapter) || !seen.Add(c.Id))
                    {
                        p.Push(new { type = "error", id = c.Id, error = "Duplicate or invalid command" }); continue;
                    }
                    recent.Enqueue(c.Id); if (recent.Count > 2048) seen.Remove(recent.Dequeue());
                    if (c.Device == "atem" && c.Action == "address" && adapter is AtemMiniAdapter mini)
                    {
                        if (c.Value is not string host || (host != "" && !AtemMiniAdapter.LocalAddress(host)))
                        {
                            p.Push(new { type = "error", id = c.Id, error = "Enter a private IPv4 address for the ATEM Mini" });
                            continue;
                        }
                        try { store.Put("atemHost",host); }
                        catch (Microsoft.Data.Sqlite.SqliteException)
                        {
                            p.Push(new { type = "error", id = c.Id, error = "Could not save ATEM address" });
                            continue;
                        }
                        mini.Configure(host);
                        if (host == "") startup.Remove("atem");
                        else startup["atem"] = store.Get("startup:atem") != "off";
                        sessions["atem"].Reconnect();
                        foreach (var peer in peers) Connections(peer);
                        p.Push(new { type = "sent", id = c.Id });
                        continue;
                    }
                    if (c.Action is "reconnect" or "startup")
                    {
                        if (!sessions.TryGetValue(c.Device, out var session) || !startup.ContainsKey(c.Device) ||
                            (c.Action == "startup" && c.Value is not ("on" or "off")))
                        {
                            p.Push(new { type = "error", id = c.Id, error = "Connection unavailable" });
                            continue;
                        }
                        if (c.Action == "reconnect") session.Reconnect();
                        else
                        {
                            try { store.Put("startup:" + c.Device, c.Value!); }
                            catch (Microsoft.Data.Sqlite.SqliteException)
                            {
                                p.Push(new { type = "error", id = c.Id, error = "Could not save startup choice" });
                                continue;
                            }
                            startup[c.Device] = c.Value == "on";
                        }
                        foreach (var peer in peers) Connections(peer);
                        p.Push(new { type = "sent", id = c.Id });
                        continue;
                    }
                    _ = Dispatch(p, adapter, c, lease.Token);
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException or WebSocketException or OperationCanceledException or ArgumentException or InvalidOperationException) { }
        finally
        {
            lock (gate) { peers.Remove(p); if (owner == p) Assign(null); }
            life.Cancel(); p.Out.Writer.TryComplete();
            try { await sender; } catch (OperationCanceledException) { } catch (WebSocketException) { }
        }
    }
    static async Task Dispatch(Peer p, IMediaAdapter adapter, Command c, CancellationToken ct)
    {
        try { await adapter.Execute(c, ct); p.Push(new { type = "sent", id = c.Id }); }
        catch (ScheduleNavigationException error) { p.Push(new { type = "error", id = c.Id, error = error.Message }); }
        catch (Exception) { p.Push(new { type = "error", id = c.Id, error = "Command unavailable. Check device status." }); }
    }
}
