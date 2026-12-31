using System.Text.Json;
using System.Threading.Channels;

public record Command(string Id, string Device, string Action, string? Value = null, string Bus = "program");
public record Source(string Id, string Name, string? Kind = null);
public record ScheduleEntry(long Id, int Slides, string? Title = null);
public record ScheduleSlide(string Id, string? Title = null, string? Text = null, bool Ready = false);
public record ScheduleView(string Item, ScheduleSlide[] Slides);
public record OverlayChannel(int Number, string? Input, bool Preview);
public record DeviceState(string Id, string Status, string[] Controls,
    Source[]? Inputs = null, string? Program = null, string? Preview = null,
    bool? Recording = null, bool? Streaming = null, bool? Listening = null,
    string? Title = null, int? Slide = null, int? Total = null, string? Text = null, int Item = 0,
    bool? Black = null, bool? Clear = null, string? Section = null,
    string? NextSection = null, string? NextText = null, bool Logo = false,
    ScheduleEntry[]? Schedule = null, string? ScheduleRevision = null, ScheduleView? Browsing = null,
    OverlayChannel[]? Overlays = null);
public record Endpoint(string Host = "", int Port = 0);
public interface IMediaAdapter
{
    DeviceState State { get; }
    event Action<DeviceState>? Changed;
    Task Run(CancellationToken token);
    Task Execute(Command command, CancellationToken token);
}

public abstract class Adapter(string id, string[] controls) : IMediaAdapter
{
    public DeviceState State { get; private set; } = new(id, "Offline", controls);
    public event Action<DeviceState>? Changed;
    protected string DeviceId => id;
    protected readonly object Gate = new();
    protected void Set(DeviceState state)
    {
        lock (Gate)
        {
            if (State == state) return;
            State = state;
            Changed?.Invoke(state);
        }
    }
    protected void Change(Func<DeviceState, DeviceState> update) { lock (Gate) Set(update(State)); }
    protected abstract Task Connect(CancellationToken token);
    protected abstract Task Send(Command command, CancellationToken token);
    readonly SemaphoreSlim writer = new(1);
    int generation;
    public async Task Run(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try { await Connect(token); }
            catch (Exception) when (token.IsCancellationRequested) { break; }
            catch (Exception e) { Console.WriteLine($"{id}: {e.Message}"); }
            finally { Interlocked.Increment(ref generation); Set(new(id, "Offline", controls)); }
            await Task.Delay(2000, token);
        }
    }
    public async Task Execute(Command c, CancellationToken token)
    {
        int session = generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(700);
        await writer.WaitAsync(timeout.Token);
        try
        {
            var s = State;
            if (session != generation || s.Status != "Connected" || c.Device != id || !s.Controls.Contains(c.Action))
                throw new InvalidOperationException("Unavailable control");
            if (c.Action == "inputs" && c.Bus is not ("program" or "preview")) throw new ArgumentException("Unknown bus");
            if (c.Action == "inputs" && s.Inputs?.Any(i => i.Id == c.Value) != true)
                throw new ArgumentException("Invalid input");
            if (c.Action is "record" or "stream" or "listen" && c.Value is not ("start" or "stop"))
                throw new ArgumentException("Specify start or stop");
            if (c.Action == "record" && s.Recording == null || c.Action == "stream" && s.Streaming == null)
                throw new InvalidOperationException("Awaiting feedback");
            await Send(c, timeout.Token);
        }
        finally { writer.Release(); }
    }
    public static readonly string[] Switch = ["inputs", "cut", "auto"];
    public static readonly string[] Slides = ["next", "previous", "nextItem", "previousItem"];
    public static readonly string[] Vmix = [.. Switch, "record", "stream", "fadeBlack"];
    public static readonly string[] Free = [.. Slides, "listen", "verseNext", "versePrevious", "scripture"];
    public static readonly string[] Easy = [.. Slides, "play", "pause"];
}

public sealed class Simulator(string kind) : Adapter(kind, kind switch
{
    "atem" => Switch,
    "vmix" => Vmix,
    "easy" => [.. Easy, "black", "clear"],
    _ => Free
})
{

    static readonly string[] Titles = ["Amazing Grace", "Welcome", "Announcements", "Closing Prayer"];
    static readonly string[] References = ["John 3:16", "Psalm 23:1", "Romans 8:28", "Psalm 46:10"];
    static readonly string[] Verses = ["For God so loved the world, that he gave his only begotten Son…",
    "The LORD is my shepherd; I shall not want.","And we know that all things work together for good to them that love God…","Be still, and know that I am God."];
    static readonly string[] Lines = ["Amazing grace! How sweet the sound", "That saved a wretch like me!", "I once was lost, but now am found,", "Was blind, but now I see.", "’Twas grace that taught my heart to fear,", "And grace my fears relieved."];
    protected override Task Connect(CancellationToken token)
    {
        var id = DeviceId;
        string[] names = id == "atem" ? ["Wide", "Pulpit", "Keys", "Guitar"] : ["ATEM", "Slides", "Playback", "Audience"];
        var state = State with { Status = "Connected" };
        Set(id switch
        {
            "atem" or "vmix" => state with
            {
                Inputs = names.Select((n, i) => new Source($"{i + 1}", n)).ToArray(),
                Program = "1",
                Preview = "2",
                Recording = id == "vmix" ? false : null,
                Streaming = id == "vmix" ? false : null
            },
            "easy" => state with { Title = Titles[0], Slide = 1, Total = 6, Text = Lines[0], Clear = false, Black = false },
            _ => state with { Title = References[0], Slide = 1, Total = 4, Text = Verses[0], Listening = false }
        });
        return Task.Delay(-1, token);
    }
    protected override Task Send(Command c, CancellationToken token)
    {
        var id = DeviceId;
        var s = State;
        int item = s.Item, slide = s.Slide ?? 1;
        bool on = c.Value == "start";
        switch (c.Action)
        {
            case "inputs": Set(c.Bus == "preview" ? s with { Preview = c.Value } : s with { Program = c.Value }); break;
            case "auto": case "cut": Set(s with { Program = s.Preview, Preview = s.Program }); break;
            case "record": Set(s with { Recording = on }); break;
            case "stream": Set(s with { Streaming = on }); break;
            case "listen": Set(s with { Listening = on }); break;
            case "black": case "fadeBlack": Set(s with { Black = s.Black != true }); break;
            case "clear": Set(s with { Clear = s.Clear != true }); break;
            case "play": case "pause": Set(s with { Text = c.Action == "play" ? "Playing" : "Paused" }); break;
            case "scripture": Set(s with { Title = c.Value, Text = "Scripture reference selected" }); break;
            default:
                if (c.Action is "nextItem" or "previousItem") { item = Math.Clamp(item + (c.Action == "nextItem" ? 1 : -1), 0, 3); slide = 1; }
                else slide = Math.Clamp(slide + (c.Action is "next" or "verseNext" ? 1 : -1), 1, s.Total ?? 1);
                var idx = (item + slide - 1) % 4;
                Set(s with
                {
                    Item = item,
                    Slide = slide,
                    Title = id == "easy" ? Titles[item] : References[idx],
                    Text = id == "easy" ? (item == 0 ? Lines[slide - 1] : $"{Titles[item]} · {slide}") : Verses[idx]
                });
                break;
        }
        return Task.CompletedTask;
    }
}
