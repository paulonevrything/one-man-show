using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Zeroconf;

public static class Wire
{
    public static async Task<string> Read(WebSocket ws, CancellationToken ct)
    {
        var bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(ws is ClientWebSocket ? 1048576 : 8192);
        try
        {
            int n = 0;
            while (n < bytes.Length)
            {
                var r = await ws.ReceiveAsync(bytes.AsMemory(n), ct);
                if (r.MessageType != WebSocketMessageType.Text) throw new IOException("Closed");
                n += r.Count;
                if (r.EndOfMessage) return Encoding.UTF8.GetString(bytes, 0, n);
            }
            throw new IOException("Oversize");
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(bytes); }
    }
}

public abstract class TcpAdapter(string id, string[] actions, Endpoint endpoint) : Adapter(id, actions)
{
    NetworkStream? stream;
    readonly SemaphoreSlim gate = new(1);
    protected async Task Write(string line, CancellationToken ct)
    {
        var connection = stream ?? throw new IOException();
        await gate.WaitAsync(ct);
        try { await connection.WriteAsync(Encoding.UTF8.GetBytes(line + "\r\n"), ct); }
        finally { gate.Release(); }
    }
    protected override async Task Connect(CancellationToken token)
    {
        var (host, port) = endpoint;
        var localEasy = DeviceId == "easy" && endpoint.IsLocal();
        if (localEasy && port == 0 && LocalEasyWorship.Port() is int discovered)
            (host, port) = ("127.0.0.1", discovered);
        if (DeviceId == "easy" && port == 0)
        {
            var hosts = await ZeroconfResolver.ResolveAsync("_ezwremote._tcp.local.", cancellationToken: token);
            string[] addresses = [];
            if (host != "" && !System.Net.IPAddress.TryParse(host, out _))
            {
                try { addresses = (await System.Net.Dns.GetHostAddressesAsync(host, token)).Select(ip => ip.ToString()).ToArray(); }
                catch (SocketException) { /* An mDNS service name may not be a DNS hostname. */ }
            }
            var h = hosts.SingleOrDefault(h => host == "" || h.IPAddress == host || addresses.Contains(h.IPAddress) ||
                addresses.Length == 0 && !System.Net.IPAddress.TryParse(host, out _) &&
                string.Equals(h.DisplayName, host, StringComparison.OrdinalIgnoreCase))
                ?? throw new IOException("EasyWorship Remote not discovered. Check Remote and the configured host.");
            host = h.IPAddress; port = h.Services.First().Value.Port;
        }
        using var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port == 0 ? 8099 : port, token);
        stream = tcp.GetStream();
        using var life = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            await Hello(life.Token);
            var read = Receive(stream, life.Token);
            var watch = Poll(life.Token);
            try { await await Task.WhenAny(read, watch); } finally { life.Cancel(); tcp.Close(); try { await Task.WhenAll(read, watch); } catch (Exception) when (life.IsCancellationRequested) { } }
        }
        finally { life.Cancel(); stream = null; }
    }
    protected virtual Task Hello(CancellationToken ct) => Task.CompletedTask;
    protected abstract Task Receive(NetworkStream input, CancellationToken ct);
    protected abstract Task Poll(CancellationToken ct);
}

public class VmixAdapter(Endpoint ep) : TcpAdapter("vmix", [.. Vmix,"overlayIn","overlayOut","overlayPreview"], ep)
{
    protected override Task Hello(CancellationToken ct) => Write("SUBSCRIBE TALLY", ct);
    protected override async Task Poll(CancellationToken ct)
    {
        while (true) { await Write("XML", ct); await Task.Delay(650, ct); }
    }
    protected override async Task Receive(NetworkStream input, CancellationToken ct)
    {
        var bytes = new byte[1];
        while (true)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(5000);
            StringBuilder line = new();
            while (line.Length < 16384)
            {
                await input.ReadExactlyAsync(bytes, limit.Token);
                if (bytes[0] == 10) break;
                if (bytes[0] != 13) line.Append((char)bytes[0]);
            }
            var parts = line.ToString().Split(' ', 3);
            if (parts[0] == "XML" && int.TryParse(parts[1], out var n) && n is > 0 and <= 16777216)
            {
                var data = new byte[n]; await input.ReadExactlyAsync(data, limit.Token);
                var state = Parse(Encoding.UTF8.GetString(data), State);
                if (!State.Equals(state)) Set(state);
            }
            else if (parts[0] == "TALLY" && parts.Length == 3 && State.Inputs is { } inputs)
            {
                // Overlay layers can light multiple tallies. Only XML identifies the buses then.
                if (parts[2].Count(x => x == '1') > 1 || parts[2].Count(x => x == '2') > 1) continue;
                var p = parts[2].IndexOf('1'); var v = parts[2].IndexOf('2');
                Change(s => s with { Program = inputs.ElementAtOrDefault(p)?.Id ?? s.Program, Preview = inputs.ElementAtOrDefault(v)?.Id ?? s.Preview });
            }
        }
    }
    public static DeviceState Parse(string xml, DeviceState s)
    {
        var root = XElement.Parse(xml);
        var nodes = root.Element("inputs")!.Elements("input").ToArray();
        var inputs = nodes.Select(i => new Source((string)i.Attribute("key")!, (string?)i.Attribute("title") ?? i.Value, (string?)i.Attribute("type"))).ToArray();
        string? Key(string name) => nodes.FirstOrDefault(i => (string?)i.Attribute("number") == root.Element(name)?.Value)?.Attribute("key")?.Value;
        bool? Flag(string name) => bool.TryParse(root.Element(name)?.Value, out var b) ? b : null;
        var overlays = root.Element("overlays")?.Elements("overlay")
            .Where(o => (string?)o.Attribute("number") is "1" or "2" or "3" or "4" or "5")
            .Select(o => new OverlayChannel((int)o.Attribute("number")!,
                nodes.FirstOrDefault(n => (string?)n.Attribute("number") == o.Value)?.Attribute("key")?.Value,
                bool.TryParse((string?)o.Attribute("preview"), out var preview) && preview))
            .ToArray() ?? [];
        return s with
        {
            Status = "Connected",
            Inputs = s.Inputs?.SequenceEqual(inputs) == true ? s.Inputs : inputs,
            Overlays = s.Overlays?.SequenceEqual(overlays) == true ? s.Overlays : overlays,
            Program = Key("active"),
            Preview = Key("preview"),
            Recording = Flag("recording"),
            Streaming = Flag("streaming"),
            Black = Flag("fadeToBlack")
        };
    }
    internal Task Snapshot(Guid key, string path, CancellationToken ct) =>
        Write($"FUNCTION SnapshotInput Input={key:D}&Value={Uri.EscapeDataString(path)}", ct);
    public static string OverlayFunction(DeviceState state, Command c)
    {
        var parts = c.Value?.Split(':', 2);
        if (parts is not [var number, var key] || number is not ("1" or "2" or "3" or "4" or "5")
            || state.Overlays?.FirstOrDefault(o => o.Number.ToString() == number) is not { } channel
            || state.Inputs?.Any(i => i.Id == key) != true)
            throw new ArgumentException("Invalid overlay or input");
        var input = " Input=" + Uri.EscapeDataString(key);
        return c.Action switch
        {
            "overlayIn" => $"OverlayInput{number}In" + input,
            "overlayPreview" => $"PreviewOverlayInput{number}" + input,
            "overlayOut" when channel.Input == key => $"OverlayInput{number}Out",
            _ => throw new ArgumentException("Overlay changed or unavailable")
        };
    }
    protected override Task Send(Command c, CancellationToken ct) => Write("FUNCTION " + (c.Action switch
    {
        "overlayIn" or "overlayOut" or "overlayPreview" => OverlayFunction(State,c),
        "inputs" => (c.Bus == "preview" ? "PreviewInput" : "Cut") + " Input=" + Uri.EscapeDataString(c.Value!),
        "record" => (c.Value == "start" ? "Start" : "Stop") + "Recording",
        "stream" => (c.Value == "start" ? "Start" : "Stop") + "Streaming",
        "fadeBlack" => "FadeToBlack",
        "cut" => "Cut",
        _ => "Fade"
    }), ct);
}

public class EasyAdapter(Endpoint ep, string uid) : TcpAdapter("easy", [.. Easy, "browseSlides", "takeSlide"], ep)
{
    SlideFeed slides = new();
    string revision = "0";
    long lastReply;
    protected override Task Hello(CancellationToken ct)
    {
        revision = "0";
        Interlocked.Exchange(ref lastReply, Environment.TickCount64);
        Change(s => s with { Status = "Pairing" });
        return Write(JsonSerializer.Serialize(new { action = "connect", uid, device_name = "StageBraid", device_type = 8, requestrev = "0" }), ct);
    }
    Task Action(string action, CancellationToken ct) => Write(JsonSerializer.Serialize(new { action, requestrev = revision }), ct);
    protected override async Task Poll(CancellationToken ct)
    {
        while (true)
        {
            await Task.Delay(2500, ct);
            await Action("heartbeat", ct);
            // EasyWorship can stay silent during an unchanged presentation.
            if (State.Status == "Connected" && Environment.TickCount64 - Interlocked.Read(ref lastReply) > 15000)
                await Action("GetLiveData", ct);
        }
    }
    protected override async Task Receive(NetworkStream input, CancellationToken ct)
    {
        using var reader = new BufferedStream(input, 16384);
        slides = new SlideFeed();
        while (true)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(35));
            var (obj, payload) = await SlideFeed.Read(reader, limit.Token);
            Interlocked.Exchange(ref lastReply, Environment.TickCount64);
            revision = obj["requestrev"]?.ToString() ?? revision;
            var action = obj["action"]?.ToString();
            if (action == "paired") Change(s => s with { Status = "Connected" });
            if (action == "notPaired") Change(s => s with { Status = "Pairing" });
            if (action == "paired") await Action("heartbeat", ct);
            if (State.Status != "Connected") continue;
            List<JsonObject> requests;
            lock (Gate)
            {
                requests = slides.Update(obj, payload);
                Change(slides.Apply);
            }
            foreach (var request in requests)
            {
                request["requestrev"] = revision;
                await Write(request.ToJsonString(), ct);
            }
        }
    }
    protected override async Task Send(Command c, CancellationToken ct)
    {
        if (c.Action is "browseSlides" or "takeSlide" or "nextItem" or "previousItem")
        {
            // Leave the hub dispatch lock before publishing a new view.
            await Task.Yield();
            List<JsonObject> requests;
            lock (Gate)
            {
                if (c.Action is "nextItem" or "previousItem") requests = [slides.Adjacent(c.Action == "nextItem")];
                else if (c.Action == "takeSlide") requests = [slides.Activate(c.Value)];
                else
                {
                    requests = slides.Browse(c.Value);
                    Change(slides.Apply);
                }
            }
            foreach (var request in requests)
            {
                request["requestrev"] = revision;
                await Write(request.ToJsonString(), ct);
            }
            return;
        }
        await Action(c.Action switch
        {
            "next" => "nextSlide",
            "previous" => "prevSlide",
            "play" => "Play",
            _ => "Pause"
        }, ct);
    }
}

public class FreeAdapter(Endpoint ep) : Adapter("free", Free)
{
    static readonly Dictionary<string, string> Actions = new()
    {
        ["next"] = "next_slide",
        ["previous"] = "previous_slide",
        ["nextItem"] = "next_project_item",
        ["previousItem"] = "previous_project_item",
        ["listen"] = "smart_toggle_stt",
        ["verseNext"] = "scripture_next",
        ["versePrevious"] = "scripture_previous",
        ["scripture"] = "start_scripture"
    };
    ClientWebSocket? socket;
    readonly SemaphoreSlim gate = new(1);
    async Task Write(string text, CancellationToken ct)
    {
        var ws = socket!;
        await gate.WaitAsync(ct);
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct); }
        finally { gate.Release(); }
    }
    Task Emit(object data, CancellationToken ct) => Write("42" + JsonSerializer.Serialize(new[] { "data", JsonSerializer.Serialize(data) }), ct);
    protected override async Task Connect(CancellationToken ct)
    {
        using var ws = new ClientWebSocket();
        socket = ws;
        await ws.ConnectAsync(new UriBuilder("ws", ep.Host, ep.Port == 0 ? 5505 : ep.Port, "/socket.io/", "?EIO=4&transport=websocket").Uri, ct);
        using var life = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            while (true)
            {
                string packet = await Wire.Read(ws, ct).WaitAsync(TimeSpan.FromSeconds(50), ct);
                if (packet.StartsWith('0')) await Write("40", ct);
                else if (packet == "2") await Write("3", ct);
                else if (packet.StartsWith("40"))
                {
                    Change(s => s with { Status = "Connected", Controls = Slides });
                    await Emit(new { action = "get_actions" }, ct);
                    _ = Poll(life.Token);
                }
                else if (packet.StartsWith("42"))
                {
                    var data = JsonNode.Parse(packet[2..])?[1];
                    if (data is JsonValue) data = JsonNode.Parse(data.ToString());
                    if (data?["action"]?.ToString() == "get_actions" && data["data"] is JsonArray list)
                    {
                        var keys = list.Select(x => x?["id"]?.ToString()).ToHashSet();
                        Change(s => s with { Controls = Actions.Where(k => keys.Contains(k.Value) || Slides.Contains(k.Key)).Select(k => k.Key).ToArray() });
                    }
                    if (data?["values"] is { } v) Change(s => s with
                    {
                        Title = v["show_name"]?.ToString(),
                        Text = v["slide_text_current"]?.ToString(),
                        Slide = int.TryParse(v["slide_number"]?.ToString(), out var i) ? i : null,
                        Total = int.TryParse(v["layout_slides"]?.ToString(), out var n) ? n : null
                    });
                }
                else if (packet.StartsWith("41") || packet.StartsWith("44")) throw new IOException("FreeShow disconnected");
            }
        }
        finally { life.Cancel(); }
    }
    async Task Poll(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await Emit(new { isVariable = true, keys = new[] { "show_name", "slide_text_current", "slide_number", "layout_slides" } }, ct);
                await Task.Delay(750, ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
    }
    protected override Task Send(Command c, CancellationToken ct) => Emit(c.Action switch
    {
        "listen" => new { action = Actions[c.Action], value = c.Value == "start" },
        "scripture" => new { action = Actions[c.Action], reference = c.Value, play = true },
        _ => (object)new { action = Actions[c.Action] }
    }, ct);
}
