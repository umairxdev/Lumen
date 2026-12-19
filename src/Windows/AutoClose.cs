using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Lumen.Windows;

public record CloseRule(string Path,int Minutes);
public sealed class AutoClose : IDisposable
{
    readonly Dictionary<int,CancellationTokenSource> pending=[];
    readonly CloseRule[] rules;
    readonly Callback changed;
    int last;
    nint hook;
    delegate void Callback(nint hook,uint type,nint hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint first,uint last,nint dll,Callback callback,uint pid,uint tid,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint h);
    [DllImport("kernel32",SetLastError=true)] static extern nint OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32",SetLastError=true)] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(nint process,uint flags,StringBuilder name,ref uint size);
    [DllImport("kernel32",SetLastError=true)] static extern bool GetProcessTimes(nint process,out long created,out long exit,out long kernel,out long user);
    static (string? Path,long Created) InspectProcess(int pid)
    {
        nint handle=OpenProcess(0x1000,false,pid);
        if(handle==0)return (null,0);
        try
        {
            uint size=1024;
            var sb=new StringBuilder((int)size);
            string? path=QueryFullProcessImageName(handle,0,sb,ref size)?sb.ToString():null;
            long created=GetProcessTimes(handle,out long c,out _,out _,out _)?c:0;
            return (path,created);
        }
        finally { CloseHandle(handle); }
    }
    public AutoClose(CloseRule[] rules)
    {
        this.rules=rules;
        changed=(_,_,hwnd,_,_,_,_)=>Changed(hwnd);
        if(rules.Length>0)
        {
            hook=SetWinEventHook(3,3,0,changed,0,0,0);
            if(hook==0)throw new InvalidOperationException("Cannot watch app switching.");
            Changed(Native.GetForegroundWindow());
        }
    }
    public static bool Eligible(string path) => !string.IsNullOrEmpty(path) &&
        !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\",StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(path,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);
    async void Changed(nint hwnd)
    {
        WindowsManager.GetWindowThreadProcessId(hwnd,out int pid);
        if(pid<=4 || pid==last || pid==Environment.ProcessId || hook==0)return;
        if (pending.Remove(pid,out var active))active.Cancel();
        int old=last;
        last=pid;
        if(old<=4)return;
        if (pending.Remove(old,out var prior))prior.Cancel();
        using var source=new CancellationTokenSource();
        pending[old]=source;
        try
        {
            var (path,created)=await Task.Run(()=>InspectProcess(old));
            var rule=rules.FirstOrDefault(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase));
            if(rule==null || !Eligible(rule.Path) || rule.Minutes is <1 or >1440)return;
            await Task.Delay(TimeSpan.FromMinutes(rule.Minutes),source.Token);
            WindowsManager.GetWindowThreadProcessId(Native.GetForegroundWindow(),out var current);
            if(current==old || hook==0)return;
            var (afterPath,afterCreated)=await Task.Run(()=>InspectProcess(old));
            if(afterCreated==created && string.Equals(afterPath,path,StringComparison.OrdinalIgnoreCase))
            {
                await Task.Run(()=>
                {
                    using var p=Process.GetProcessById(old);
                    if(!p.HasExited)p.CloseMainWindow();
                });
            }
        }
        catch(Exception) { } // Process exited, protected, or no longer eligible.
        finally { if(pending.GetValueOrDefault(old)==source)pending.Remove(old); }
    }
    public void Dispose()
    {
        if(hook!=0)UnhookWinEvent(hook);
        hook=0;
        foreach(var source in pending.Values.ToArray())source.Cancel();
        GC.KeepAlive(changed);
    }
}

public static class Installed
{
    public static string[] Names()
    {
        HashSet<string> names=new(StringComparer.OrdinalIgnoreCase);
        foreach(var hive in new[] {RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[] {RegistryView.Registry64,RegistryView.Registry32})
        {
            using var root=RegistryKey.OpenBaseKey(hive,view);
            using var entries=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if(entries==null)continue;
            foreach (var id in entries.GetSubKeyNames())
            {
                try
                {
                    using var item=entries.OpenSubKey(id);
                    if(item?.GetValue("DisplayName") is string name && name!="" && item.GetValue("SystemComponent") is not 1)
                        names.Add(name);
                }
                catch(UnauthorizedAccessException){ }
            }
        }
        return names.OrderBy(x=>x).ToArray();
    }
}
