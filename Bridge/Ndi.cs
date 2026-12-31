using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

// NDI SDK C ABI. The runtime stays on the host and is never bundled.
internal static class Ndi
{
    const string Lib = "Processing.NDI.Lib.x64.dll";
    [StructLayout(LayoutKind.Sequential)]
    struct SourceInfo { public IntPtr Name, Address; }
    [StructLayout(LayoutKind.Sequential)]
    struct FindOptions { public int Local; public IntPtr Groups, Extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct ReceiveOptions
    {
        public SourceInfo Source;
        public int Color, Bandwidth, Fields;
        public IntPtr Name;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct VideoFrame
    {
        public int Width, Height, Format, Numerator, Denominator;
        public float Aspect;
        public int Scan;
        public long Timecode;
        public IntPtr Pixels;
        public int Stride;
        public IntPtr Metadata;
        public long Timestamp;
    }
    [DllImport(Lib)] static extern byte NDIlib_initialize();
    [DllImport(Lib)] static extern IntPtr NDIlib_find_create_v2(ref FindOptions options);
    [DllImport(Lib)] static extern IntPtr NDIlib_find_get_current_sources(IntPtr finder, out int count);
    [DllImport(Lib)] static extern IntPtr NDIlib_recv_create_v3(ref ReceiveOptions options);
    [DllImport(Lib)] internal static extern void NDIlib_recv_destroy(IntPtr receiver);
    [DllImport(Lib)] static extern int NDIlib_recv_capture_v3(IntPtr receiver, out VideoFrame video,
        IntPtr audio, IntPtr metadata, uint timeout);
    [DllImport(Lib)] static extern void NDIlib_recv_free_video_v2(IntPtr receiver, ref VideoFrame video);
    static readonly Lazy<IntPtr> Finder = new(Initialize);
    static IntPtr Initialize()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return 0;
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] folders = [
            Path.Combine(programs, "NDI", "NDI 6 Runtime", "v6"),
            Path.Combine(programs, "NDI", "NDI 6 Tools", "Runtime"),
            Path.Combine(programs, "Softouch", "EasyWorship 8", "NDI"),
            Path.Combine(programs, "Softouch", "EasyWorship 7", "NDI")
        ];
        foreach (var folder in folders)
        {
            if (!NativeLibrary.TryLoad(Path.Combine(folder, Lib), out var handle)) continue;
            NativeLibrary.SetDllImportResolver(typeof(Ndi).Assembly,
                (name, _, _) => name == Lib ? handle : IntPtr.Zero);
            if (NDIlib_initialize() == 0) return 0;
            var options = new FindOptions { Local = 1 };
            return NDIlib_find_create_v2(ref options);
        }
        return 0;
    }
    public static bool Available => Finder.Value != 0;
    public static string[] Sources()
    {
        if (!Available) return [];
        lock (Finder)
        {
            var ptr = NDIlib_find_get_current_sources(Finder.Value, out int count);
            List<string> result = [];
            for (int i = 0; ptr != 0 && i < count; i++)
            {
                var source = Marshal.PtrToStructure<SourceInfo>(ptr + i * Marshal.SizeOf<SourceInfo>());
                if (Marshal.PtrToStringUTF8(source.Name) is string name) result.Add(name);
            }
            return result.Distinct().Order().ToArray();
        }
    }
    public static IntPtr Open(string source)
    {
        if (!Sources().Contains(source)) return 0;
        var options = new ReceiveOptions { Color = 0, Bandwidth = 0 };
        options.Source.Name = Marshal.StringToCoTaskMemUTF8(source);
        try { return NDIlib_recv_create_v3(ref options); }
        finally { Marshal.FreeCoTaskMem(options.Source.Name); }
    }
    [SupportedOSPlatform("windows")]
    public static byte[]? Read(IntPtr receiver)
    {
        int type = NDIlib_recv_capture_v3(receiver, out var video, 0, 0, 200);
        if (type == 4) throw new IOException("NDI source disconnected");
        if (type != 1) return null;
        try
        {
            if (video.Pixels == 0 || video.Width is < 1 or > 8192 || video.Height is < 1 or > 8192 ||
                video.Stride < video.Width * 4 || video.Format is not (0x41524742 or 0x58524742)) return null;
            using var frame = new Bitmap(video.Width, video.Height, video.Stride, PixelFormat.Format32bppRgb, video.Pixels);
            var scale = Math.Min(1d, Math.Min(960d / video.Width, 540d / video.Height));
            using var small = scale < 1 ? new Bitmap(frame, Math.Max(1,(int)(video.Width * scale)), Math.Max(1,(int)(video.Height * scale))) : null;
            using var data = new MemoryStream();
            (small ?? frame).Save(data, ImageFormat.Jpeg);
            return data.ToArray();
        }
        finally { NDIlib_recv_free_video_v2(receiver, ref video); }
    }
}
