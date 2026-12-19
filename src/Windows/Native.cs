using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Lumen.Windows;

public static class Native
{
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint hwnd);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32")] public static extern bool RegisterHotKey(nint h, int id, uint mods, int vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] public static extern nint MonitorFromWindow(nint hwnd, int flags);
    [DllImport("user32")] public static extern bool GetMonitorInfo(nint monitor, ref Monitor info);
    [DllImport("user32")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint monitor, int mode, out uint x, out uint y);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);

    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Monitor
    {
        public int Size;
        public Rect Screen, Work;
        public int Flags;
    }
    [StructLayout(LayoutKind.Sequential)] struct PixelSize { public int Width, Height; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageFactory
    {
        void GetImage(PixelSize size, int flags, out nint bitmap);
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IImageFactory item);

    public static BitmapSource? Icon(string path, int size)
    {
        if (path.StartsWith(@"\\") || path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        SHCreateItemFromParsingName(path, 0, typeof(IImageFactory).GUID, out var item);
        nint handle = 0;
        try
        {
            item.GetImage(new PixelSize { Width = size, Height = size }, 4, out handle);
            var src = Imaging.CreateBitmapSourceFromHBitmap(handle, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            if (handle != 0) DeleteObject(handle);
            Marshal.FinalReleaseComObject(item);
        }
    }
}

public sealed class Hotkeys(nint handle) : IDisposable
{
    readonly Dictionary<int,(string Name,Action Run)> actions=new();
    public string? Lookup(int id)=>actions.TryGetValue(id,out var value)?value.Name:null;
    int serial;
    public int FirstId => actions.Keys.FirstOrDefault();
    public bool Add(string shortcut, Action action)
    {
        if (!Parse(shortcut, out uint mods, out int key)) return false;
        serial = serial % 0xbfff + 1;
        if (!Native.RegisterHotKey(handle, serial, mods | 0x4000, key)) return false;
        actions[serial]=(shortcut,action);
        return true;
    }
    public static readonly string[] HyperChoices = ["Off","Ctrl+Shift+Alt","Ctrl+Alt","Ctrl+Shift","Alt+Shift"];
    // Resolve only explicitly assigned Lumen shortcuts. No system key hooks.
    public static string Resolve(string shortcut,string hyper)
    {
        if(!shortcut.StartsWith("Hyper+",StringComparison.OrdinalIgnoreCase))return shortcut;
        return HyperChoices.Contains(hyper) && hyper!="Off" && !shortcut[6..].Contains('+') ? hyper+"+"+shortcut[6..] : "";
    }
    public static bool Parse(string shortcut, out uint mods, out int key)
    {
        key = 0;
        mods = 0;
        var parts = shortcut.ToUpperInvariant().Split('+', StringSplitOptions.TrimEntries);
        foreach (var mod in parts[..^1])
        {
            uint value = mod switch { "ALT" => 1, "CTRL" => 2, "SHIFT" => 4, _ => 0 };
            if (value == 0 || (value & mods) != 0) return false;
            mods |= value;
        }
        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        if (mods < 1 || mods == 4 || int.TryParse(name, out _) || !Enum.TryParse<Key>(name, true, out var parsed)) return false;
        if (parsed is not (>= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24 or Key.Space or Key.OemComma or Key.OemPeriod)) return false;
        key = KeyInterop.VirtualKeyFromKey(parsed);
        return key != 0;
    }
    public void Invoke(int id) => actions.GetValueOrDefault(id).Run?.Invoke();
    public void Dispose()
    {
        foreach (int id in actions.Keys) Native.UnregisterHotKey(handle, id);
        actions.Clear();
    }
}
