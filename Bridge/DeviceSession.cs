using System.Threading.Channels;

// One reader per app. Collapse repeated taps and wait for the old socket to
// close before opening another one, including when an automatic retry is due.
public sealed class DeviceSession(IMediaAdapter adapter)
{
    readonly Channel<bool> requests = Channel.CreateBounded<bool>(1);
    public bool Loaded { get; private set; }

    public void Reconnect()
    {
        Loaded = true;
        requests.Writer.TryWrite(true);
    }

    public async Task Run(CancellationToken stop)
    {
        while (await requests.Reader.WaitToReadAsync(stop))
        {
            requests.Reader.TryRead(out _);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop);
            var running = adapter.Run(lifetime.Token);
            try { await requests.Reader.WaitToReadAsync(stop); }
            finally
            {
                await lifetime.CancelAsync();
                try { await running; }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                catch (Exception e) { Console.WriteLine($"{adapter.State.Id}: {e.Message}"); }
            }
        }
    }
}
