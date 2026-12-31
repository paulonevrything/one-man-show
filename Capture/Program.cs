using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

internal static class Program
{
    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICaptureInterop
    {
        IntPtr CreateForWindow(IntPtr hwnd, ref Guid iid);
    }
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(nint adapter, int driver, nint software, int flags, nint levels,
        int count, int version, out nint device, out int level, out nint context);
    [DllImport("d3d11.dll")]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
    static IDirect3DDevice CreateDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, 32, 0, 0, 7, out var device, out _, out var context));
        var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        nint dxgi = 0, native = 0;
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in iid, out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out native));
            return MarshalInterface<IDirect3DDevice>.FromAbi(native);
        }
        finally
        {
            if (native != 0) Marshal.Release(native);
            if (dxgi != 0) Marshal.Release(dxgi);
            Marshal.Release(context);
            Marshal.Release(device);
        }
    }
    static GraphicsCaptureItem Item(nint window)
    {
        var factory = GraphicsCaptureItem.As<ICaptureInterop>();
        var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        var raw = factory.CreateForWindow(window, ref iid);
        try { return MarshalInterface<GraphicsCaptureItem>.FromAbi(raw); }
        finally { Marshal.Release(raw); }
    }
    static async Task Main(string[] args)
    {
        if (args is ["devices"]) { await VideoDevices.List(); return; }
        if (args.Length != 1 || args[0] is not ("vmix" or "easy" or "usb")) return;
        Surfaces.SetProcessDpiAwarenessContext(-4);
        var app = args[0];
        var inputs = JsonSerializer.Deserialize<Dictionary<string,string>>(Console.ReadLine()!)!;
        // A closed input pipe means the bridge has exited, even if this is a static slide.
        _ = Task.Run(() => { Console.ReadLine(); Environment.Exit(0); });
        if (app == "usb") { await VideoDevices.Stream(inputs["source"]); return; }
        var window = Surfaces.Find(app);
        if (window == 0 || !GraphicsCaptureSession.IsSupported()) return;
        using var device = CreateDevice();
        var target = Item(window);
        var size = target.Size;
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
        using var session = pool.CreateCaptureSession(target);
        session.IsCursorCaptureEnabled = false;
        bool closed = false;
        target.Closed += (_,_) => Volatile.Write(ref closed, true);
        session.StartCapture();
        var bounds = new Size(size.Width, size.Height);
        var pixels = GC.AllocateArray<byte>(checked(size.Width * size.Height * 4), pinned:true);
        using var image = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppRgb,
            Marshal.UnsafeAddrOfPinnedArrayElement(pixels,0));
        using var output = new BinaryWriter(Console.OpenStandardOutput());
        long check = 0;
        var stills = app == "vmix" && inputs.Remove("$stills");
        Dictionary<string,Rectangle> crops = [];
        while (!Volatile.Read(ref closed))
        {
            var start = Environment.TickCount64;
            if (start >= check)
            {
                if (Surfaces.Find(app) != window) return;
                var updated = app == "easy" ? new Dictionary<string,Rectangle> { ["easy"] = new Rectangle(Point.Empty,bounds) } :
                    Surfaces.Tiles(window, inputs, bounds);
                foreach (var key in crops.Keys.Except(updated.Keys)) { output.Write(key); output.Write(0); }
                output.Flush();
                crops = updated;
                check = start + 400;
            }
            using var frame = pool.TryGetNextFrame();
            if (frame == null || crops.Count == 0) { await Task.Delay(10); continue; }
            if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height) return;
            using var cpu = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
            cpu.CopyToBuffer(pixels.AsBuffer());
            foreach (var (key, crop) in crops)
            {
                var scale = Math.Min(1, Math.Min(960d / crop.Width, 540d / crop.Height));
                using var tile = new Bitmap((int)(crop.Width * scale),(int)(crop.Height * scale));
                using (var graphics = Graphics.FromImage(tile))
                    graphics.DrawImage(image, new Rectangle(Point.Empty,tile.Size), crop, GraphicsUnit.Pixel);
                using var buffer = new MemoryStream();
                tile.Save(buffer, ImageFormat.Jpeg);
                output.Write(key);
                output.Write((int)buffer.Length);
                output.Write(buffer.GetBuffer(),0,(int)buffer.Length);
            }
            output.Flush();
            GC.KeepAlive(pixels);
            var wait = (stills ? 200 : 33) - (int)(Environment.TickCount64 - start);
            if (wait > 0) await Task.Delay(wait);
        }
    }
}
