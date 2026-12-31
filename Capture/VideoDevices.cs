using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

internal static class VideoDevices
{
    static string Id(DeviceInformation camera) =>
        "usb:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(camera.Id)));
    internal static async Task List()
    {
        var devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        Console.WriteLine(JsonSerializer.Serialize(devices.ToDictionary(Id, d => d.Name)));
    }
    internal static async Task Stream(string selected)
    {
        var devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        var camera = devices.SingleOrDefault(d => Id(d) == selected);
        if (camera == null) return;
        using var capture = new MediaCapture();
        await capture.InitializeAsync(new MediaCaptureInitializationSettings {
            VideoDeviceId = camera.Id, StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly
        });
        var source = capture.FrameSources.Values
            .Where(s => s.Info.SourceKind == MediaFrameSourceKind.Color &&
                s.Info.MediaStreamType is MediaStreamType.VideoRecord or MediaStreamType.VideoPreview)
            .OrderByDescending(s => s.CurrentFormat?.VideoFormat?.Width ?? 0).FirstOrDefault();
        if (source == null) return;
        using var reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
        reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        if (await reader.StartAsync() != MediaFrameReaderStartStatus.Success) return;
        using var output = new BinaryWriter(Console.OpenStandardOutput());
        byte[] pixels = [];
        long last = Environment.TickCount64;
        while (Environment.TickCount64 - last < 5000)
        {
            using var frame = reader.TryAcquireLatestFrame();
            using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap == null) { await Task.Delay(6); continue; }
            last = Environment.TickCount64;
            int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
            int bytes = checked(width * height * 4);
            if (pixels.Length != bytes) pixels = GC.AllocateArray<byte>(bytes, pinned:true);
            bitmap.CopyToBuffer(pixels.AsBuffer());
            using var image = new Bitmap(width, height, width * 4, PixelFormat.Format32bppRgb,
                Marshal.UnsafeAddrOfPinnedArrayElement(pixels,0));
            var scale = Math.Min(1, Math.Min(1280d / width, 720d / height));
            using var small = scale < 1 ? new Bitmap(image, (int)(width*scale), (int)(height*scale)) : null;
            using var data = new MemoryStream();
            (small ?? image).Save(data, ImageFormat.Jpeg);
            output.Write("usb");
            output.Write((int)data.Length);
            output.Write(data.GetBuffer(), 0, (int)data.Length);
            output.Flush();
            GC.KeepAlive(pixels);
            var wait = 33 - (int)(Environment.TickCount64 - last);
            if (wait > 0) await Task.Delay(wait);
        }
        await reader.StopAsync();
    }
}
