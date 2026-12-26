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
        if (DeviceId == "easy" && port == 0)
        {
            var hosts = await ZeroconfResolver.ResolveAsync("_ezwremote._tcp.local.");
            var h = hosts.Single(h => host == "" || h.IPAddress == host || h.DisplayName == host);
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

public class VmixAdapter(Endpoint ep) : TcpAdapter("vmix", Vmix, ep)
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
                var p = parts[2].IndexOf('1'); var v = parts[2].IndexOf('2');
                Change(s => s with { Program = inputs.ElementAtOrDefault(p)?.Id ?? s.Program, Preview = inputs.ElementAtOrDefault(v)?.Id ?? s.Preview });
            }
        }
    }
    public static DeviceState Parse(string xml, DeviceState s)
    {
        var root = XElement.Parse(xml);
        var nodes = root.Element("inputs")!.Elements("input").ToArray();
        var inputs = nodes.Select(i => new Source((string)i.Attribute("key")!, (string?)i.Attribute("title") ?? i.Value)).ToArray();
        string? Key(string name) => nodes.FirstOrDefault(i => (string?)i.Attribute("number") == root.Element(name)?.Value)?.Attribute("key")?.Value;
        bool? Flag(string name) => bool.TryParse(root.Element(name)?.Value, out var b) ? b : null;
        return s with
        {
            Status = "Connected",
            Inputs = s.Inputs?.SequenceEqual(inputs) == true ? s.Inputs : inputs,
            Program = Key("active"),
            Preview = Key("preview"),
            Recording = Flag("recording"),
            Streaming = Flag("streaming"),
            Black = Flag("fadeToBlack")
        };
    }
    protected override Task Send(Command c, CancellationToken ct) => Write("FUNCTION " + (c.Action switch
    {
        "inputs" => (c.Bus == "preview" ? "PreviewInput" : "Cut") + " Input=" + Uri.EscapeDataString(c.Value!),
        "record" => (c.Value == "start" ? "Start" : "Stop") + "Recording",
        "stream" => (c.Value == "start" ? "Start" : "Stop") + "Streaming",
        "fadeBlack" => "FadeToBlack",
        "cut" => "Cut",
        _ => "Fade"
    }), ct);
}

public class EasyAdapter(Endpoint ep, string uid) : TcpAdapter("easy", Easy, ep)
{
    string revision = "0";
    protected override Task Hello(CancellationToken ct)
    {
        Change(s => s with { Status = "Pairing" });
        return Write(JsonSerializer.Serialize(new { action = "connect", uid, device_name = "One Man Show", device_type = 8, requestrev = "0" }), ct);
    }
    Task Action(string action, CancellationToken ct) => Write(JsonSerializer.Serialize(new { action, requestrev = revision }), ct);
    protected override async Task Poll(CancellationToken ct)
    {
        while (true) { await Task.Delay(5000, ct); await Action("heartbeat", ct); }
    }
    protected override async Task Receive(NetworkStream input, CancellationToken ct)
    {
        using var reader = new StreamReader(input);
        while (await reader.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(35), ct) is { } line)
        {
            if (line.Length == 0) continue;
            var obj = JsonNode.Parse(line)!;
            revision = obj["requestrev"]?.ToString() ?? revision;
            var action = obj["action"]?.ToString();
            if (action == "paired") Change(s => s with { Status = "Connected" });
            if (action == "notPaired") Change(s => s with { Status = "Pairing" });
            if (action != "heartbeat") await Action("heartbeat", ct);
        }
    }
    protected override Task Send(Command c, CancellationToken ct) => Action(c.Action switch
    {
        "next" => "nextSlide",
        "previous" => "prevSlide",
        "nextItem" => "nextSchedule",
        "previousItem" => "prevSchedule",
        "play" => "Play",
        _ => "Pause"
    }, ct);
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
