using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Diagnostics;
using System.Text.Json;
using Forms = System.Windows.Forms;

class Tray : Application
{
    readonly string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StageBraid");
    readonly Window window = new() { Title = "StageBraid · Bridge", Width = 540, Height = 780 };
    readonly StackPanel stack = new() { Margin = new Thickness(20) };
    readonly ComboBox addresses = new();
    readonly TextBlock info = new() { TextWrapping = TextWrapping.Wrap };
    readonly Image qr = new() { Width = 158, Height = 158 };
    readonly TextBox config = new() { Height = 130, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    Process bridge, video;
    string FileAt(string name) => Path.Combine(dir, name);
    void Button(string title, Action action)
    {
        var b = new Button { Content = title, Margin = new Thickness(0, 4, 0, 0), Height = 32 };
        b.Click += (_, _) => { try { action(); } catch (Exception e) { MessageBox.Show(e.Message); } };
        stack.Children.Add(b);
    }
    string Url => addresses.SelectedIndex == 0 ? "http://127.0.0.1:5080" : "https://" + addresses.Text + ":8443";
    void Stop()
    {
        if (bridge is { HasExited: false }) { bridge.Kill(true); bridge.WaitForExit(); }
        if (video is { HasExited: false }) video.Kill(true);
    }
    void Start()
    {
        using var json = JsonDocument.Parse(config.Text);
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new Exception("Enter a JSON object.");
        File.WriteAllText(FileAt("devices.json"), config.Text);
        Stop();
        qr.Source = null;
        var ip = addresses.Text;
        var lan = addresses.SelectedIndex > 0;
        File.Delete(FileAt("pair.txt"));
        bridge = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "StageBraid.Bridge.exe"), lan ? "--lan " + ip : "")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        });
        var worker = Path.Combine(AppContext.BaseDirectory, "StageBraid.Video.exe");
        if (File.Exists(worker)) video = Process.Start(new ProcessStartInfo(worker) { UseShellExecute = false, CreateNoWindow = true });
        var url = Url;
        info.Text = "Starting " + url;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var process = bridge;
        timer.Tick += (_, _) =>
        {
            if (process != bridge || bridge.HasExited) { timer.Stop(); if (process == bridge) info.Text = "Bridge stopped. Check configuration and port."; return; }
            info.Text = url;
            if (lan && File.Exists(FileAt("pair.txt")) && File.Exists(FileAt("pair.png")))
            {
                info.Text += "   Pairing code   " + File.ReadAllText(FileAt("pair.txt"));
                if (qr.Source == null)
                {
                    var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
                    img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    img.UriSource = new Uri(FileAt("pair.png")); img.EndInit(); qr.Source = img;
                }
            }
        }; timer.Start();
    }
    [STAThread]
    static void Main()
    {
        var app = new Tray(); app.Init(); app.Run();
    }
    void Init()
    {
        Directory.CreateDirectory(dir);
        window.Content = new ScrollViewer { Content = stack };
        var logo = new BitmapImage(new Uri("pack://application:,,,/StageBraid.ico"));
        window.Icon = logo;
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        heading.Children.Add(new Image { Source = logo, Width = 36, Height = 36, Margin = new Thickness(0, 0, 10, 0) });
        heading.Children.Add(new TextBlock { Text = "StageBraid", FontSize = 24, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(heading);
        stack.Children.Add(new TextBlock { Text = "Choose the private network address for tablet access." });
        stack.Children.Add(addresses);
        addresses.Items.Add("This computer only");
        foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork))
            if (ip.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _]) addresses.Items.Add(ip.ToString());
        addresses.SelectedIndex = 0;
        stack.Children.Add(new TextBlock { Text = "Device configuration · {} for simulator", Margin = new Thickness(0, 10, 0, 4) });
        config.Text = File.Exists(FileAt("devices.json")) ? File.ReadAllText(FileAt("devices.json")) : "{}"; stack.Children.Add(config);
        Button("Apply and restart bridge", Start);
        stack.Children.Add(info); stack.Children.Add(qr);
        Button("Open dashboard", () => Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true }));
        Button("Show certificate folder", () => Process.Start("explorer.exe", dir));
        Button("New pairing code", () => File.WriteAllText(FileAt("pair.request"), ""));
        Button("Revoke all tablets", () => { if (MessageBox.Show("Disconnect all tablets?", "StageBraid", MessageBoxButton.YesNo) == MessageBoxResult.Yes) File.WriteAllText(FileAt("revoke.request"), ""); });
        using var stream = GetResourceStream(logo.UriSource).Stream;
        var icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Visible = true, Text = "StageBraid" };
        icon.DoubleClick += (_, _) => { window.Show(); window.Activate(); };
        icon.ContextMenuStrip = new Forms.ContextMenuStrip();
        icon.ContextMenuStrip.Items.Add("Settings", null, (_, _) => window.Show());
        icon.ContextMenuStrip.Items.Add("Exit", null, (_, _) => { Stop(); icon.Dispose(); Shutdown(); });
        window.Closing += (_, e) => { e.Cancel = true; window.Hide(); };
        window.Show();
    }
}
