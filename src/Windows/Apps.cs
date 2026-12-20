using Lumen.Core;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace Lumen.Windows;

public sealed class Apps : IDisposable
{
    static readonly string[] Menus = [Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)];
    static readonly ConcurrentDictionary<char, bool> LocalDrives = new();
    readonly Lock gate = new();
    readonly List<FileSystemWatcher> watchers = [];
    readonly Sta shell = new("App discovery");
    readonly Timer timer;
    readonly string cache;
    Entry[]? lastCatalog;
    volatile bool stopped;
    public event Action<Entry[]>? Changed;
    public event Action<string>? Error;
    public Apps(string root)
    {
        cache = Path.Combine(root, "apps.json");
        timer = new(_ => Refresh(), null, -1, -1);
    }
    public void Start()
    {
        if (stopped) return;
        foreach (var dir in Menus.Where(Directory.Exists))
        {
            try
            {
                var watcher = new FileSystemWatcher(dir) { IncludeSubdirectories = true };
                watcher.Changed += Schedule;
                watcher.Created += Schedule;
                watcher.Deleted += Schedule;
                watcher.Renamed += Schedule;
                watcher.Error += Schedule;
                lock (gate)
                {
                    if (stopped) { watcher.Dispose(); return; }
                    watcher.EnableRaisingEvents = true;
                    watchers.Add(watcher);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error?.Invoke("App refresh unavailable for one menu."); }
        }
        Refresh();
    }
    void Schedule(object sender, EventArgs e)
    {
        lock (gate) { if (!stopped) timer.Change(800, -1); }
    }
    static bool SameCatalog(Entry[]? a, Entry[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].Id != b[i].Id || a[i].Title != b[i].Title || a[i].Target != b[i].Target || a[i].Resolved != b[i].Resolved) return false;
        return true;
    }
    public async void Refresh()
    {
        try
        {
            var list = await shell.Run(Discover).ConfigureAwait(false);
            if (list.Length == 0 || stopped) return;
            var prior = lastCatalog ?? Disk.Load<Entry[]>(cache, false);
            if (SameCatalog(prior, list))
            {
                lastCatalog = list;
                return;
            }
            lastCatalog = list;
            Changed?.Invoke(list);
            await shell.Run(() => { Disk.Save(cache, list, false); return true; }).ConfigureAwait(false);
        }
        catch (Exception) { if (!stopped) Error?.Invoke("Could not refresh the app catalog."); }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int len, nint data, uint flags);
        void GetIDList(out nint id);
        void SetIDList(nint id);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int len);
        void SetDescription(string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int len);
        void SetWorkingDirectory(string path);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int len);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out ushort key);
        void SetHotkey(ushort key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation(nint path,int count,out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
        void Resolve(nint owner,uint options);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
    public static (string Path, string Args) ReadLink(string file)
    {
        var link = (ILink)Activator.CreateInstance(Type.GetTypeFromCLSID(new("00021401-0000-0000-C000-000000000046"), true)!)!;
        try
        {
            ((IPersistFile)link).Load(file, 0);
            var path = new StringBuilder(1024);
            var args = new StringBuilder(1024);
            link.GetPath(path, path.Capacity, 0, 4); // raw, no Resolve, prompts or link tracking
            link.GetArguments(args, args.Capacity);
            return (Environment.ExpandEnvironmentVariables(path.ToString()), args.ToString());
        }
        finally { Marshal.FinalReleaseComObject(link); }
    }
    public static bool Local(string path) => Path.IsPathFullyQualified(path) && path.Length >= 3 && path[1] == ':'
        && LocalDrives.GetOrAdd(char.ToUpperInvariant(path[0]), drive =>
        {
            try { return new DriveInfo(drive + @":\").DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram; }
            catch { return false; }
        });
    public static Entry[] Discover()
    {
        var found = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var menu in Menus.Where(Directory.Exists))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Hidden };
            try
            {
                foreach (var file in Directory.EnumerateFiles(menu, "*.lnk", options))
                {
                    try
                    {
                        var (target, args) = ReadLink(file);
                        if (target.Length > 0 && (!Local(target) || !File.Exists(target))) continue;
                        if (target.Length > 0 && Path.GetExtension(target).ToLowerInvariant() is not (".exe" or ".com" or ".msc" or ".cpl" or ".cmd" or ".bat" or ".appref-ms")) continue;
                        var key = (target.Length > 0 ? target : file).ToUpperInvariant() + "\0" + args;
                        string id = "app:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key)));
                        found.TryAdd(key, new(id, Kind.App, Path.GetFileNameWithoutExtension(file), file, "", file, "shortcut", target));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException) { }
                }
            }
            catch (IOException) { }
        }
        dynamic? app = null, folder = null, items = null;
        try
        {
            app = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!);
            folder = app!.NameSpace("shell:AppsFolder");
            items = folder!.Items();
            int count = items!.Count;
            for (int i = 0; i < count; i++)
            {
                dynamic? item = null;
                try
                {
                    item = items.Item(i);
                    if (item == null) continue;
                    string path = item.Path;
                    if (string.IsNullOrEmpty(path) || !path.Contains('!') || path.Contains('\\')) continue;
                    string title = item.Name;
                    string target = @"shell:AppsFolder\" + path;
                    if (!string.IsNullOrWhiteSpace(title))
                        found.TryAdd(path, new("package:" + path, Kind.App, title, target, "", target, "package"));
                }
                catch (COMException) { }
                finally { Release(item); }
            }
        }
        catch (COMException) { }
        finally { Release(items); Release(folder); Release(app); }
        return found.Values.OrderBy(x => x.Title).ToArray();
    }
    static void Release(object? obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj); }
    public static string Location(Entry e) => !string.IsNullOrEmpty(e.Resolved) ? e.Resolved : e.Target;
    [DllImport("shell32",CharSet=CharSet.Unicode)]
    static extern bool SHObjectProperties(nint hwnd,int type,string name,string? page);

    public static bool Launch(Entry e, Operation op)
    {
        if (e.Source != "package")
        {
            if (!Path.Exists(e.Target)) throw new FileNotFoundException("This item is no longer available.");
            if (e.Source == "shortcut")
            {
                var (path, _) = ReadLink(e.Target);
                if (path.Length > 0 && (!Local(path) || !File.Exists(path))) throw new IOException("The shortcut target is unavailable.");
            }
        }
        if (op == Operation.Properties)
        {
            if (!SHObjectProperties(0,2,e.Target,null)) throw new IOException("Properties unavailable.");
            return true;
        }
        ProcessStartInfo info = new(e.Target) { UseShellExecute = true };
        if (op == Operation.Reveal) info = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + Location(e) + "\"") { UseShellExecute = true };
        if (op == Operation.Elevate) info.Verb = "runas";
        if (e.Source == "package")
        {
            info = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true };
            info.ArgumentList.Add(e.Target);
        }
        using var process = Process.Start(info);
        return true;
    }
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool Installed => string.Equals(Environment.ProcessPath,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Brand.Name,Brand.Name+".exe"),
        StringComparison.OrdinalIgnoreCase);
    static string LoginLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Brand.Name+" sign-in.lnk");
    public static void WriteLoginLink(string path,string exe)
    {
        var link=(ILink)Activator.CreateInstance(Type.GetTypeFromCLSID(new("00021401-0000-0000-C000-000000000046"),true)!)!;
        try
        {
            link.SetPath(exe);
            link.SetArguments("--hidden");
            ((IPersistFile)link).Save(path,true);
        }
        finally { Marshal.FinalReleaseComObject(link); }
    }
    public static bool AtLogin()
    {
        try
        {
            if(!Installed)return Registry.GetValue(@"HKEY_CURRENT_USER\"+Run,Brand.Name,null) is string value &&
                value.Equals("\""+Environment.ProcessPath+"\" --hidden",StringComparison.OrdinalIgnoreCase);
            if(!Path.IsPathFullyQualified(LoginLink) || !File.Exists(LoginLink))return false;
            var target=ReadLink(LoginLink);
            return string.Equals(target.Path,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) && target.Args=="--hidden";
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or COMException){return false;}
    }
    public static void AtLogin(bool enabled)
    {
        if(Installed)
        {
            if(!Path.IsPathFullyQualified(LoginLink))throw new IOException("The Windows Startup folder is unavailable.");
            if(File.Exists(LoginLink) && !AtLogin())throw new IOException("A different shortcut already uses this sign-in name.");
            using var preferences = Registry.CurrentUser.CreateSubKey(@"Software\Lumen");
            if(enabled)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LoginLink)!);
                WriteLoginLink(LoginLink,Environment.ProcessPath!);
                preferences.DeleteValue("StartupDisabled",false);
                // Clean up stale portable Run entry so sign-in launches the installed edition.
                try
                {
                    using var runKey=Registry.CurrentUser.OpenSubKey(Run,true);
                    if(runKey?.GetValue(Brand.Name) is string old && old.EndsWith("\\"+Brand.Name+".exe\" --hidden",StringComparison.OrdinalIgnoreCase))
                        runKey.DeleteValue(Brand.Name,false);
                }
                catch { }
            }
            else
            {
                File.Delete(LoginLink);
                preferences.SetValue("StartupDisabled",1,RegistryValueKind.DWord);
            }
            return;
        }
        using var key=Registry.CurrentUser.CreateSubKey(Run);
        if(enabled)
        {
            if(key.GetValue(Brand.Name) is string old && !old.EndsWith("\\"+Brand.Name+".exe\" --hidden",StringComparison.OrdinalIgnoreCase))
                throw new IOException("Another program already uses this sign-in name.");
            key.SetValue(Brand.Name,"\""+Environment.ProcessPath+"\" --hidden");
        }
        else if(AtLogin())key.DeleteValue(Brand.Name,false);
    }
    public void Dispose()
    {
        lock (gate)
        {
            stopped = true;
            foreach (var w in watchers) w.Dispose();
            watchers.Clear();
            timer.Dispose();
        }
        shell.Dispose();
    }
}
