using System.IO.Pipes;
using System.Text.Json.Nodes;

public static class AtemProvider
{
    public static IMediaAdapter Make(Endpoint ep)
    {
#if ATEM
        return new AtemAdapter(ep);
#else
        Console.WriteLine("ATEM requires an SDK-enabled build.");
        return new Unconfigured("atem");
#endif
    }
}
public class VideoProxy
{
    readonly SemaphoreSlim gate = new(1);
    async Task<IResult> Call(JsonObject request)
    {
        try
        {
            using var timeout = new CancellationTokenSource(6500);
            using var pipe = new NamedPipeClientStream(".", "OneManShow.Video", PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(350, timeout.Token);
            using var reader = new StreamReader(pipe);
            using var writer = new StreamWriter(pipe) { AutoFlush = true };
            await writer.WriteLineAsync(request.ToJsonString());
            return Results.Json(JsonNode.Parse((await reader.ReadLineAsync(timeout.Token))!));
        }
        catch (Exception) { return Results.StatusCode(503); }
    }
    public Task<IResult> Sources() => Call(new() { ["op"] = "sources" });
    public async Task<IResult> Offer(JsonObject offer)
    {
        if (!await gate.WaitAsync(0)) return Results.StatusCode(409);
        try { offer["op"] = "offer"; return await Call(offer); } finally { gate.Release(); }
    }
}
