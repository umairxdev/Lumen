using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Lumen.Core;
using Microsoft.Win32;

namespace Lumen.Windows;

public record TaskInfo(int Pid,string Name,long Started,long Memory,TimeSpan Cpu,string? Path)
{
    public string Display=>$"{Name}   ·   PID {Pid}    ·    {Memory/1048576:N0} MB    ·    CPU {Cpu.TotalSeconds:N1} s";
}
public static class SystemTools
{
    [DllImport("user32")] static extern bool LockWorkStation();
    [DllImport("powrprof")] static extern bool SetSuspendState(bool hibernate,bool force,bool disableWake);
    [DllImport("user32")] static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);
    [DllImport("kernel32")] static extern bool IsProcessCritical(nint handle,out bool critical);
    public static readonly Dictionary<string,string> Links=new()
    {
        ["WiFi Settings"]="network-wifi",["Bluetooth Settings"]="bluetooth",["Windows Settings"]="",
        ["Display Settings"]="display",["Windows Update"]="windowsupdate",["Installed Apps and Uninstall"]="appsfeatures",
        ["Default Apps"]="defaultapps",["Notifications"]="notifications",["Choose Input and Output Devices"]="sound",
        ["Volume Mixer"]="apps-volume",["Language Settings"]="regionlanguage",["Mouse Settings"]="mousetouchpad",
        ["Storage Settings"]="storagesense",["Power Settings"]="powersleep",["Accessibility"]="easeofaccess",
        ["Network Settings"]="network-status",["Taskbar Settings"]="taskbar",["Personalization"]="personalization",
        ["Startup Apps"]="startupapps",["Clipboard Settings"]="clipboard",["About Windows"]="about"
    };
    public static readonly Dictionary<string,byte> Media=new()
    {
        ["Mute or Unmute"]=173,["Volume Down"]=174,["Volume Up"]=175,["Next Track"]=176,["Previous Track"]=177,["Stop Media"]=178,["Play or Pause"]=179
    };
    public static readonly string[] Power=["Lock","Sleep","Restart","Shut Down"];
    public static IEnumerable<Entry> Commands()
    {
        foreach(string title in Links.Keys) yield return new("system:"+title,Kind.Command,title,title,"Settings");
        foreach(string title in Media.Keys) yield return new("system:"+title,Kind.Command,title,title,"Media");
        foreach(string title in Power) yield return new("power:"+title,Kind.Command,title,title,"Confirmation required");
        foreach(string title in WindowsManager.Commands) yield return new("window:"+title,Kind.Command,title,title,"Window");
    }
    public static void Execute(string command)
    {
        if(Links.TryGetValue(command,out string? path))
        {
            using var p=Process.Start(new ProcessStartInfo("ms-settings:"+path){UseShellExecute=true});
        }
        else if(Media.TryGetValue(command,out var key)) { keybd_event(key,0,1,0);keybd_event(key,0,3,0); }
        else throw new InvalidOperationException("Unknown command.");
    }
    public static void PowerAction(string command,bool confirmed)
    {
        if(!confirmed || !Power.Contains(command))throw new InvalidOperationException("Confirmation required.");
        if(command=="Lock") { if(!LockWorkStation())throw new InvalidOperationException("Lock unavailable."); }
        else if(command=="Sleep") { if(!SetSuspendState(false,false,false))throw new InvalidOperationException("Sleep unavailable."); }
        else
        {
            using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),command=="Restart"?"/r /t 0":"/s /t 0")
                { UseShellExecute=false,CreateNoWindow=true });
        }
    }
    public static List<TaskInfo> Processes(CancellationToken token)
    {
        List<TaskInfo> result=[];
        foreach(var p in Process.GetProcesses())
        using(p)
        {
            if(token.IsCancellationRequested)continue;
            try
            {
                if(p.Id<=4 || p.Id==Environment.ProcessId || p.SessionId==0)continue;
                result.Add(new(p.Id,p.ProcessName,p.StartTime.ToUniversalTime().Ticks,p.WorkingSet64,p.TotalProcessorTime,p.MainModule?.FileName));
            }
            catch(Exception) { } // Exited or inaccessible.
        }
        return result.OrderByDescending(p=>p.Memory).ToList();
    }
    public static void Close(TaskInfo task,bool force,bool confirmed)
    {
        if(!confirmed || task.Pid<=4 || task.Pid==Environment.ProcessId) throw new InvalidOperationException("Confirmation required.");
        using var p=Process.GetProcessById(task.Pid);
        using var me=Process.GetCurrentProcess();
        if(p.StartTime.ToUniversalTime().Ticks!=task.Started || p.ProcessName!=task.Name || p.SessionId!=me.SessionId ||
           !IsProcessCritical(p.Handle,out bool critical) || critical) throw new InvalidOperationException("The target changed or is protected.");
        if(force)p.Kill();
        else if(!p.CloseMainWindow())throw new InvalidOperationException("No responsive main window accepted the close request.");
    }
    public static string? Winget => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is string folder &&
        Path.Combine(folder,@"Microsoft\WindowsApps\winget.exe") is string exe && File.Exists(exe) ? exe:null;
    public static string[] PackageArgs(string action,string query,bool offline,bool confirmed)
    {
        if (offline || !confirmed || query.Length is 0 or >180 || query.StartsWith('-') || query.Any(char.IsControl)) throw new InvalidOperationException("Check the query, connectivity preference and confirmation.");
        if(action=="search")return ["search","--query",query,"--source","winget","--disable-interactivity"];
        if(action is not ("install" or "upgrade") || !query.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
            throw new FormatException("Enter the exact package ID.");
        return [action,"--id",query,"--exact","--source","winget","--interactive"];
    }
    public static async Task<string> Package(string[] args,CancellationToken token)
    {
        var info=new ProcessStartInfo(Winget??throw new InvalidOperationException("WinGet not found.")){UseShellExecute=false};
        foreach(var arg in args)info.ArgumentList.Add(arg);
        if(args[0]=="search") {info.CreateNoWindow=true;info.RedirectStandardOutput=true;info.RedirectStandardError=true;}
        using var p=Process.Start(info)??throw new InvalidOperationException("WinGet could not start.");
        if(!info.RedirectStandardOutput) return "WinGet opened. Review the installer and any consent prompts.";
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var output=p.StandardOutput.ReadToEndAsync(deadline.Token);
        var error=p.StandardError.ReadToEndAsync(deadline.Token);
        try {await p.WaitForExitAsync(deadline.Token);}
        catch(OperationCanceledException) { if(!p.HasExited)p.Kill();throw; }
        return (await output + Environment.NewLine + await error).Trim();
    }
}
