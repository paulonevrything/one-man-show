using System.Buffers.Binary;
using System.Text.Json.Nodes;

// The Remote stream interleaves CRLF JSON with length-prefixed binary payloads.
// A text reader can consume the beginning of the next binary slide list.
public sealed class SlideFeed
{
    public static async Task<(JsonObject Header, byte[] Payload)> Read(Stream stream, CancellationToken ct)
    {
        using var line = new MemoryStream();
        var one = new byte[1];
        while (true)
        {
            await stream.ReadExactlyAsync(one, ct);
            if (one[0] == 10)
            {
                if (line.Length > 0) break;
                continue;
            }
            if (one[0] != 13) line.WriteByte(one[0]);
            if (line.Length > 1048576) throw new IOException("Oversized Remote header");
        }
        var header = JsonNode.Parse(line.ToArray())!.AsObject();
        var size = header["size"]?.ToString() ?? "0";
        if (!int.TryParse(size, out var length) || length is < 0 or > 8388608)
            throw new IOException("Invalid Remote frame size");
        var payload = new byte[length];
        if (length > 0) await stream.ReadExactlyAsync(payload, ct);
        return (header, payload);
    }

    record Row(long Id, long Revision);
    Row[] rows = [];
    long presentation, live, current;
    int kind;
    bool initialized, black, clear, logo;
    int index = -1;
    string? title, section, text, nextSection, nextText;
    static long Number(JsonNode? n) => long.TryParse(n?.ToString(), out var value) ? value : 0;
    static bool Flag(JsonNode? n) => n?.ToString() is "true" or "True" or "1";
    static string? Content(JsonNode? node)
    {
        var s = node?.ToString().Trim();
        return s?.Length > 4096 ? s[..4096] : s;
    }
    JsonObject Info(long id, long rev) => new()
    {
        ["action"] = "getSlideInfo", ["pres_rowid"] = presentation,
        ["rectype"] = kind, ["slide_rowid"] = id, ["revision"] = rev
    };
    public List<JsonObject> Update(JsonObject msg, byte[] payload)
    {
        List<JsonObject> requests = [];
        switch (msg["action"]?.ToString())
        {
            case "status":
                black = Flag(msg["black"]);
                clear = Flag(msg["clear"]);
                logo = Flag(msg["logo"]);
                var pres = Number(msg["pres_rowid"]);
                var rev = Number(msg["liverev"]);
                var type = (int)Number(msg["rectype"]);
                var slide = Number(msg["slide_rowid"]);
                var changed = !initialized || presentation != pres || live != rev || kind != type;
                if (changed)
                {
                    initialized = true;
                    (presentation, live, kind) = (pres, rev, type);
                    rows = [];
                    title = null;
                    if (slide != 0 || rev != 0)
                    {
                        requests.Add(new() { ["action"] = "GetLiveData" });
                        requests.Add(Info(0, 1));
                    }
                }
                if (changed || current != slide)
                {
                    current = slide;
                    section = text = nextSection = nextText = null;
                    index = Array.FindIndex(rows, r => r.Id == current);
                    if (current != 0) requests.Add(Info(current, index >= 0 ? rows[index].Revision : 1));
                    if (index >= 0 && index + 1 < rows.Length)
                        requests.Add(Info(rows[index + 1].Id, rows[index + 1].Revision));
                }
                break;
            case "LiveData":
                if (!initialized || payload.Length < 40 ||
                    BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(4)) != live ||
                    BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(12)) != presentation) break;
                int count = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(28));
                if (count < 0 || count > (payload.Length - 40) / 16) break;
                rows = new Row[count];
                for (int i = 0; i < count; ++i)
                    rows[i] = new(BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(40 + 16 * i)),
                        BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(48 + 16 * i)));
                index = Array.FindIndex(rows, r => r.Id == current);
                if (index >= 0 && rows[index].Revision != 1) requests.Add(Info(current, rows[index].Revision));
                if (index >= 0 && index + 1 < count)
                    requests.Add(Info(rows[index + 1].Id, rows[index + 1].Revision));
                break;
            case "slideInfo":
                if (!initialized || Number(msg["pres_rowid"]) != presentation || Number(msg["rectype"]) != kind) break;
                var id = Number(msg["slide_rowid"]);
                var label = Content(msg["title"]);
                var body = Content(msg["content"]);
                if (id == 0) title = label;
                else if (id == current) (section, text) = (label, body);
                else if (index >= 0 && index + 1 < rows.Length && rows[index + 1].Id == id)
                    (nextSection, nextText) = (label, body);
                break;
        }
        return requests;
    }

    public DeviceState Apply(DeviceState state) => state with
    {
        Title = title, Section = section, Text = text, NextSection = nextSection, NextText = nextText,
        Slide = index < 0 ? null : index + 1, Total = rows.Length == 0 ? null : rows.Length,
        Black = black, Clear = clear, Logo = logo
    };
}
