using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

internal static class Surfaces
{
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public Rectangle Rect => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    delegate bool Visit(nint window, nint state);
    [DllImport("user32")] static extern bool EnumWindows(Visit f, nint state);
    [DllImport("user32")] static extern bool EnumChildWindows(nint parent, Visit f, nint state);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int pid);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern nint GetParent(nint window);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Bounds rect);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder text, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attr, out Bounds rect, int length);
    [DllImport("user32")] internal static extern bool SetProcessDpiAwarenessContext(nint mode);
    static string Name(nint window, bool type = false)
    {
        var text = new StringBuilder(512);
        if (type) GetClassName(window, text, 512);
        else GetWindowText(window, text, 512);
        return text.ToString();
    }
    static List<nint> Children(nint parent)
    {
        List<nint> handles = [];
        EnumChildWindows(parent, (c, _) => { if (IsWindowVisible(c)) handles.Add(c); return true; }, 0);
        return handles;
    }
    internal static nint Find(string app)
    {
        var pids = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName(app == "easy" ? "EasyWorship" : "vMix64"))
            using (p) pids.Add(p.Id);
        List<nint> candidates = [];
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out int pid);
            if (!pids.Contains(pid) || !IsWindowVisible(window) || IsIconic(window)) return true;
            if (app == "easy" && Name(window,true) == "FMTForm_LiveOutput" &&
                Children(window).Any(c => Name(c,true) == "sdDirectXHandle" &&
                    Name(c).StartsWith("autoname_flo_preswin_Main_"))) candidates.Add(window);
            if (app == "vmix" && Name(window,true).StartsWith("WindowsForms10.Window.") &&
                Name(window).StartsWith("vMix ") && Name(window).Contains(" x64")) candidates.Add(window);
            return true;
        }, 0);
        return candidates.Count == 1 ? candidates[0] : 0;
    }
    internal static Dictionary<string,Rectangle> Tiles(nint window, Dictionary<string,string> inputs, Size size)
    {
        Dictionary<string,Rectangle> tiles = [];
        if (IsIconic(window) || !IsWindowVisible(window)) return tiles;
        if (DwmGetWindowAttribute(window, 9, out var outer, 16) != 0 || outer.Rect.Size != size) return tiles;
        var children = Children(window);
        foreach (var (key, title) in inputs)
        {
            if (string.IsNullOrWhiteSpace(title) || inputs.Values.Count(n => n == title) != 1) continue;
            List<Rectangle> matches = [];
            foreach (var button in children)
            {
                if (!Name(button,true).StartsWith("WindowsForms10.BUTTON") || Name(button) != title) continue;
                if (!GetWindowRect(button, out var head)) continue;
                var parent = GetParent(button);
                foreach (var panel in children)
                {
                    if (GetParent(panel) != parent || !Name(panel,true).StartsWith("WindowsForms10.Window.") ||
                        !GetWindowRect(panel,out var view) || head.Left != view.Left || head.Right != view.Right ||
                        Math.Abs(head.Bottom - view.Top) > 1 || view.Rect.Height < 48 ||
                        view.Rect.Width < 90 || !outer.Rect.Contains(view.Rect)) continue;
                    var crop = view.Rect;
                    crop.Offset(-outer.Left, -outer.Top);
                    matches.Add(crop);
                }
            }
            if (matches.Count > 0) tiles[key] = matches.MaxBy(r => r.Width);
        }
        return tiles;
    }
}
