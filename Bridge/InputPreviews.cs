using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Security.Cryptography;

// Only the bridge chooses snapshot paths. Keep one capture in flight for the
// entire mixer, and share recently resized JPEGs between viewing tablets.
public sealed class InputPreviews(VmixAdapter mixer, string dataDirectory)
{
    record Frame(byte[] Bytes, string Tag, long Expires);
    readonly Dictionary<Guid, Frame> cache = [];
    readonly SemaphoreSlim capture = new(1);
    long nextCapture;
    public async Task<IResult> Get(Guid key, HttpContext context)
    {
        if (!OperatingSystem.IsWindows()) return Results.NotFound();
        var ct = context.RequestAborted;
        context.Response.Headers.CacheControl = "private, no-cache";
        if (!await capture.WaitAsync(3500, ct)) return Results.StatusCode(503);
        try
        {
            var inputs = mixer.State.Inputs;
            if (inputs == null || mixer.State.Status != "Connected") return Results.StatusCode(503);
            var source = inputs.FirstOrDefault(i => Guid.TryParse(i.Id, out var id) && id == key);
            if (source == null) return Results.NotFound();
            if (!cache.TryGetValue(key, out var frame) || frame.Expires <= Environment.TickCount64)
            {
                var wait = nextCapture - Environment.TickCount64;
                if (wait > 0) await Task.Delay((int)wait, ct);
                nextCapture = Environment.TickCount64 + 150;
                var jpeg = await Capture(key, ct);
                if (jpeg == null) return Results.StatusCode(503);
                if (cache.Count >= 64) cache.Remove(cache.MinBy(pair => pair.Value.Expires).Key);
                var tag = "\"" + Convert.ToHexString(SHA256.HashData(jpeg)) + "\"";
                cache[key] = frame = new(jpeg, tag, Environment.TickCount64 + (source.Kind == "Image" ? 3500 : 360));
            }
            context.Response.Headers.ETag = frame.Tag;
            return context.Request.Headers.IfNoneMatch == frame.Tag
                ? Results.StatusCode(304) : Results.Bytes(frame.Bytes, "image/jpeg");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
            or System.Runtime.InteropServices.ExternalException)
        {
            return Results.StatusCode(503);
        }
        finally { capture.Release(); }
    }

    [SupportedOSPlatform("windows")]
    async Task<byte[]?> Capture(Guid key, CancellationToken ct)
    {
        var path = Path.GetFullPath(Path.Combine(dataDirectory, $"preview-{Guid.NewGuid():N}.jpg"));
        await mixer.Snapshot(key, path, ct);
        // Once vMix accepts the request, finish cleanup even if the panel closes.
        try
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                await Task.Delay(35);
                if (!File.Exists(path)) continue;
                try
                {
                    using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                    if (file.Length < 4) continue;
                    file.Seek(-2, SeekOrigin.End);
                    if (file.ReadByte() != 255 || file.ReadByte() != 217) continue;
                    file.Position = 0;
                    using var source = Image.FromStream(file);
                    var scale = Math.Min(1d, Math.Min(640d / source.Width, 480d / source.Height));
                    using var resized = new Bitmap(source, Math.Max(1, (int)(source.Width * scale)),
                        Math.Max(1, (int)(source.Height * scale)));
                    using var result = new MemoryStream();
                    resized.Save(result, ImageFormat.Jpeg);
                    return result.ToArray();
                }
                catch (IOException) { /* Snapshot is still being written. */ }
            }
            return null;
        }
        finally { File.Delete(path); }
    }
}
