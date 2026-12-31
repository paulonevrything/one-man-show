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
    long? scheduleRevision;
    ScheduleEntry[]? schedule;
    Dictionary<long, Row[]> scheduleRows = [];
    ScheduleView? browsing;
    JsonObject? status;

    public List<JsonObject> Browse(string? item)
    {
        if (scheduleRevision == null || !long.TryParse(item, out var id) || !scheduleRows.TryGetValue(id, out var slides))
            throw new ArgumentException("Unknown schedule item");
        browsing = new(id.ToString(), slides.Select(row => new ScheduleSlide(row.Id.ToString())).ToArray());
        return slides.Select(row => new JsonObject {
            ["action"]="getSlideInfo", ["rectype"]=0, ["pres_rowid"]=id,
            ["slide_rowid"]=row.Id, ["revision"]=row.Revision
        }).ToList();
    }

    public JsonObject Activate(string? target)
    {
        // Validate against the current roster, including its full 64-bit revision.
        if (target?.Split(':') is not [var revision, var item, var slide] ||
            status == null || revision != scheduleRevision?.ToString() ||
            browsing?.Item != item || !browsing.Slides.Any(s => s.Id == slide && s.Ready))
            throw new ArgumentException("Schedule changed or slide unavailable");
        return ScheduleTarget(long.Parse(item), long.Parse(slide), false);
    }

    public JsonObject Adjacent(bool forward)
    {
        // Legacy remotes without a schedule feed can only use relative commands.
        if (scheduleRevision == null)
            return new() { ["action"] = forward ? "nextSchedule" : "prevSchedule" };
        if (schedule == null) throw new ScheduleNavigationException("Waiting for the EasyWorship schedule.");
        int position = kind == 0 ? Array.FindIndex(schedule, s => s.Id == presentation) : -1;
        if (position < 0 && !string.IsNullOrWhiteSpace(title) &&
            schedule.All(s => s.Title != null) && schedule.Count(s => s.Title == title) == 1)
            position = Array.FindIndex(schedule, s => s.Title == title);
        if (position < 0)
            throw new ScheduleNavigationException("Cannot identify the live item. Choose a slide in Schedule.");
        int destination = position + (forward ? 1 : -1);
        if (destination < 0 || destination >= schedule.Length)
            throw new ScheduleNavigationException(forward ? "Last schedule item reached." : "First schedule item reached.");
        var target = schedule[destination];
        if (scheduleRows[target.Id] is not [var first, ..])
            throw new ScheduleNavigationException("That schedule item has no slides.");
        return ScheduleTarget(target.Id, first.Id, true);
    }

    JsonObject ScheduleTarget(long item, long slide, bool preserveMask)
    {
        if (status == null || scheduleRevision == null) throw new InvalidOperationException();
        return new JsonObject {
            ["action"]="status", ["rectype"]=0, ["pres_rowid"]=item,
            ["slide_rowid"]=slide, ["pres_no"]=0, ["slide_no"]=0,
            ["schedulerev"]=scheduleRevision.ToString(), ["liverev"]=live.ToString(),
            ["permissions"]=Number(status["permissions"]), ["imagehash"]=status["imagehash"]?.ToString() ?? "",
            ["black"]=preserveMask && black, ["clear"]=preserveMask && clear, ["logo"]=preserveMask && logo
        };
    }

    // ScheduleData has a count and revision followed by variable-length presentations.
    // Each presentation has a 28-byte header and 16 bytes per slide.
    void ReadSchedule(ReadOnlySpan<byte> data, List<JsonObject> requests)
    {
        if (data.Length < 12 || BinaryPrimitives.ReadInt64LittleEndian(data[4..]) != scheduleRevision) return;
        var count = BinaryPrimitives.ReadInt32LittleEndian(data);
        data = data[12..];
        if (count < 0 || count > data.Length / 28 || count > 4096) return;
        var items = new ScheduleEntry[count];
        Dictionary<long, Row[]> next = [];
        for (var i = 0; i < count; i++)
        {
            if (data.Length < 28) return;
            var id = BinaryPrimitives.ReadInt64LittleEndian(data);
            var slides = BinaryPrimitives.ReadInt32LittleEndian(data[16..]);
            if (slides < 0 || slides > (data.Length - 28) / 16) return;
            items[i] = new(id, slides);
            var slideRows = new Row[slides];
            for (int j = 0; j < slides; j++)
            {
                var pair = data[(28 + 16 * j)..];
                slideRows[j] = new(BinaryPrimitives.ReadInt64LittleEndian(pair),
                    BinaryPrimitives.ReadInt64LittleEndian(pair[8..]));
            }
            next[id] = slideRows;
            data = data[(28 + slides * 16)..];
        }
        schedule = items;
        scheduleRows = next;
        foreach (var item in items)
            requests.Add(new() { ["action"] = "getSlideInfo", ["pres_rowid"] = item.Id,
                ["rectype"] = 0, ["slide_rowid"] = 0, ["revision"] = 1 });
    }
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
                status = msg;
                if (long.TryParse(msg["schedulerev"]?.ToString(), out var revision) && revision != scheduleRevision)
                {
                    scheduleRevision = revision;
                    schedule = null;
                    scheduleRows.Clear();
                    browsing = null;
                    requests.Add(new() { ["action"] = "GetScheduleData" });
                }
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
                    rows = kind == 0 && scheduleRows.TryGetValue(pres, out var known) ? known : [];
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
            case "ScheduleData":
                ReadSchedule(payload, requests);
                if (kind == 0 && scheduleRows.TryGetValue(presentation, out var scheduled))
                {
                    rows = scheduled;
                    index = Array.FindIndex(rows, r => r.Id == current);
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
                if (browsing != null && Number(msg["rectype"]) == 0 &&
                    msg["pres_rowid"]?.ToString() == browsing.Item && Number(msg["slide_rowid"]) != 0)
                {
                    var pos = Array.FindIndex(browsing.Slides, s => s.Id == msg["slide_rowid"]?.ToString());
                    if (pos >= 0 && Number(msg["revision"]) == scheduleRows[long.Parse(browsing.Item)][pos].Revision)
                    {
                        var updated = browsing.Slides.ToArray();
                        updated[pos] = new(updated[pos].Id, Content(msg["title"]), Content(msg["content"]), true);
                        browsing = browsing with { Slides = updated };
                    }
                }
                if (schedule != null && Number(msg["rectype"]) == 0 && Number(msg["slide_rowid"]) == 0)
                {
                    var entry = Array.FindIndex(schedule, item => item.Id == Number(msg["pres_rowid"]));
                    if (entry >= 0)
                    {
                        schedule = [.. schedule];
                        schedule[entry] = schedule[entry] with { Title = Content(msg["title"]) };
                    }
                }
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
        Black = black, Clear = clear, Logo = logo, Schedule = schedule,
        ScheduleRevision = scheduleRevision?.ToString(), Browsing = browsing
    };
}

public sealed class ScheduleNavigationException(string message) : InvalidOperationException(message);
