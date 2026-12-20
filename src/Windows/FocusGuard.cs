using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lumen.Windows;

/// <summary>A reversible focus nudge. No app is closed, hidden, hooked in-process or modified.</summary>
public sealed class FocusGuard : IDisposable
{
    delegate void WinEvent(nint hook,uint evt,nint hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint first,uint last,nint dll,WinEvent callback,uint pid,uint tid,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    readonly WinEvent handler;
    nint hook;
    public FocusGuard(string excluded,Action<string> redirect)
    {
        var names=excluded.Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        handler=async (_,_,window,_,_,_,_)=>
        {
            try
            {
                GetWindowThreadProcessId(window,out int pid);
                if(pid==0) return;
                string name=await Task.Run(()=>
                {
                    try { using var p=Process.GetProcessById(pid);return p.ProcessName; }
                    catch(Exception){return "";}
                });
                if(hook!=0 && (names.Contains(name)||names.Contains(name+".exe")) && Native.GetForegroundWindow()==window) redirect(name);
            }
            catch { }
        };
        if(names.Count>0)
        {
            hook=SetWinEventHook(3,3,0,handler,0,0,2);
            if(hook==0) throw new InvalidOperationException("Windows cannot observe foreground changes.");
        }
    }
    public void Dispose()
    {
        if(hook!=0) UnhookWinEvent(hook);
        hook=0;
        GC.KeepAlive(handler);
    }
}
