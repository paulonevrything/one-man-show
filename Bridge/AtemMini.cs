using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

// First mix/effects block on a four-input Mini. USB is a separate video path.
public sealed class AtemMiniAdapter(Endpoint endpoint) : Adapter("atem", Switch)
{
    static readonly Source[] Hdmi = Enumerable.Range(1,4).Select(i => new Source(i.ToString(), $"HDMI {i}")).ToArray();
    static readonly byte[] Hello = Convert.FromHexString("101453AB00000000003A00000100000000000000");
    const int Data = 1, NewSession = 2, Resend = 8, Ack = 16;
    volatile string host = endpoint.Host;
    volatile Link? link;
    public string Host => host;
    public void Configure(string address) => host = address;

    public static bool LocalAddress(string value) =>
        IPAddress.TryParse(value, out var address) && address.ToString() == value &&
        address.GetAddressBytes() is [10,_,_,_] or [172,>=16 and <=31,_,_] or [192,168,_,_] or [169,254,_,_];

    static ushort Read(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
    static void Put(byte[] data, int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), (ushort)value);
    static byte[] Packet(int flags, int session, int length = 12)
    {
        var bytes = new byte[length];
        Put(bytes,0,(flags << 11) | length);
        Put(bytes,2,session);
        return bytes;
    }

    sealed class Link(UdpClient socket, string address)
    {
        public readonly UdpClient Socket = socket;
        public readonly string Address = address;
        public int Session, Sequence;
        public volatile Pending? Waiting;
        public readonly CancellationTokenSource Abort = new();
    }
    sealed record Pending(int Number, TaskCompletionSource Done);

    protected override async Task Connect(CancellationToken token)
    {
        var address = host;
        if (string.IsNullOrEmpty(address)) { await Task.Delay(Timeout.Infinite, token); return; }
        var ip = IPAddress.Parse(address);
        using var socket = new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(ip, endpoint.Port == 0 ? 9910 : endpoint.Port);
        var current = new Link(socket, address);
        using var abort = current.Abort;
        using var life = CancellationTokenSource.CreateLinkedTokenSource(token, abort.Token);
        var ct = life.Token;
        Change(s => s with { Status = "Connecting" });
        try
        {
            await socket.SendAsync(Hello, ct);
            int last = -1;
            string? program = null, preview = null;
            bool initialized = false;
            long syncDeadline = Environment.TickCount64 + 8000;
            long gapDeadline = 0;
            var backlog = new Dictionary<int,byte[]>();
            while (true)
            {
                life.CancelAfter(4000);
                var packet = (await socket.ReceiveAsync(ct)).Buffer;
                if (packet.Length < 12 || (Read(packet,0) & 2047) != packet.Length) continue;
                if ((!initialized && Environment.TickCount64 > syncDeadline) ||
                    (gapDeadline != 0 && Environment.TickCount64 > gapDeadline))
                    throw new IOException("Incomplete ATEM state");
                int flags = packet[0] >> 3, session = Read(packet,2), number = Read(packet,10);
                if ((flags & NewSession) != 0)
                {
                    if (last >= 0) throw new IOException("ATEM session changed");
                    last = number;
                    await Acknowledge(socket, session, last, ct);
                    continue;
                }
                if (last < 0) continue;
                if (current.Session != 0 && session != current.Session) continue;
                if ((flags & Resend) != 0) throw new IOException("ATEM requested resync");
                if ((flags & Ack) != 0 && current.Waiting is { } pending && Read(packet,4) == pending.Number)
                    pending.Done.TrySetResult();
                if ((flags & Data) == 0 || number >= 32768) continue;
                current.Session = session;
                int distance = (number - last) & 32767;
                if (distance is > 0 and < 16384)
                {
                    if (distance > 256) throw new IOException("ATEM sequence gap");
                    backlog[number] = packet;
                    while (backlog.Remove((last+1) & 32767, out var ordered))
                    {
                        last = (last+1) & 32767;
                        Apply(ordered.AsSpan(12), ref program, ref preview, ref initialized);
                    }
                    if (backlog.Count == 0) gapDeadline = 0;
                    else if (gapDeadline == 0) gapDeadline = Environment.TickCount64 + 650;
                }
                await Acknowledge(socket, session, last, ct);
                if (!initialized || program == null || preview == null || host != address || backlog.Count != 0) continue;
                link = current;
                if (State.Status != "Connected" || State.Program != program || State.Preview != preview)
                    Set(new("atem","Connected",Switch,Hdmi,program,preview));
            }
        }
        finally
        {
            link = null;
            current.Waiting?.Done.TrySetCanceled();
        }
    }

    static ValueTask<int> Acknowledge(UdpClient socket, int session, int number, CancellationToken ct)
    {
        var message = Packet(Ack, session);
        Put(message,4,number);
        return socket.SendAsync(message, ct);
    }

    static void Apply(ReadOnlySpan<byte> data, ref string? program, ref string? preview, ref bool initialized)
    {
        while (!data.IsEmpty)
        {
            if (data.Length < 8 || Read(data,0) < 8 || Read(data,0) > data.Length)
                throw new IOException("Invalid ATEM command length");
            var block = data[..Read(data,0)];
            data = data[block.Length..];
            var type = block[4..8];
            if (type.SequenceEqual("InCm"u8)) initialized = true;
            if (block.Length < 12 || block[8] != 0) continue;
            if (type.SequenceEqual("PrgI"u8)) program = Read(block,10).ToString();
            if (type.SequenceEqual("PrvI"u8)) preview = Read(block,10).ToString();
        }
    }

    protected override async Task Send(Command c, CancellationToken ct)
    {
        var current = link;
        if (current == null || current.Address != host) throw new IOException("ATEM not ready");
        var bytes = Packet(Data, current.Session, 24);
        var number = current.Sequence = (current.Sequence+1) & 32767;
        Put(bytes,10,number);
        Put(bytes,12,12);
        var operation = c.Action switch
        {
            "inputs" => c.Bus == "preview" ? "CPvI" : "CPgI",
            "cut" => "DCut",
            "auto" => "DAut",
            _ => throw new ArgumentException("Unsupported switcher operation")
        };
        Encoding.ASCII.GetBytes(operation, bytes.AsSpan(16));
        if (c.Action == "inputs") Put(bytes,22,int.Parse(c.Value!));
        var wait = new Pending(number, new(TaskCreationOptions.RunContinuationsAsynchronously));
        current.Waiting = wait;
        try
        {
            await current.Socket.SendAsync(bytes, ct);
            // Never repeat an unconfirmed cut. Reconnect for authoritative state.
            await wait.Done.Task.WaitAsync(ct);
        }
        catch
        {
            if (link == current) current.Abort.Cancel();
            throw;
        }
        finally { current.Waiting = null; }
    }
}
