using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Lumen.Core;
using Rect = Lumen.Windows.Native.Rect;

namespace Lumen.Windows;

public record WindowItem(nint Handle,int Pid,string Process,string Title,Rect Bounds,Rect Work)
{
    public string Display=>$"{Title}    ·    {Process}";
}
public record Tile(string Process,int Index,double X,double Y,double Width,double Height,int Screen,bool Maximized);
public record Layout(string Id,string Name,Tile[] Tiles);
public sealed class WindowsManager
{
    delegate bool Visit(nint hwnd,nint value);
    delegate bool ScreenVisit(nint monitor,nint dc,nint rect,nint extra);
    [DllImport("user32")] static extern bool EnumWindows(Visit next,nint param);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint dc,nint rect,ScreenVisit visit,nint param);
    [DllImport("user32")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] static extern bool IsZoomed(nint hwnd);
    [DllImport("user32")] static extern bool ShowWindowAsync(nint hwnd,int command);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,StringBuilder text,int length);
    [DllImport("user32",EntryPoint="GetWindowLongPtrW")] static extern nint Style(nint hwnd,int index);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32")] static extern bool GetWindowRect(nint hwnd,out Rect rect);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint hwnd,int attribute,out int cloaked,int size);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint hwnd,int attribute,out Rect rect,int size);
    [DllImport("user32")] static extern bool GetWindowPlacement(nint hwnd,ref Placement value);
    [DllImport("user32")] static extern bool SetWindowPlacement(nint hwnd,ref Placement value);
    [StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public int Size,Flags,Show,MinX,MinY,MaxX,MaxY;
        public Rect Normal;
    }
    readonly List<(nint Handle,int Pid,Placement Position)> undo=[];
    public static readonly string[] Commands = ["Left Half","Right Half","Top Half","Bottom Half","Left Third","Middle Third","Right Third","Left Two Thirds","Right Two Thirds",
        "Top Left Quarter","Top Right Quarter","Bottom Left Quarter","Bottom Right Quarter","Center","Larger","Smaller","Maximize","Restore","Next Monitor","Previous Monitor","Undo Layout"];
    static Rect Area(nint monitor)
    {
        Native.Monitor info=new() {Size=Marshal.SizeOf<Native.Monitor>()};
        if(!Native.GetMonitorInfo(monitor,ref info)) throw new InvalidOperationException("Monitor unavailable.");
        return info.Work;
    }
    static List<nint> Screens()
    {
        List<nint> screens=[];
        EnumDisplayMonitors(0,0,(m,_,_,_)=>{screens.Add(m);return true;},0);
        return screens;
    }
    public static WindowItem? Inspect(nint h)
    {
        if(!IsWindowVisible(h) || (Style(h,-20) & 0x80)!=0 || (Style(h,-16)&0x40000000)!=0) return null;
        GetWindowThreadProcessId(h,out int pid);
        if(pid==Environment.ProcessId || pid<=4) return null;
        if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked!=0)return null;
        var title=new StringBuilder(1024);
        if(GetWindowText(h,title,title.Capacity)==0 || title.ToString()=="Program Manager") return null;
        try
        {
            using var p=Process.GetProcessById(pid);
            if(!GetWindowRect(h,out Rect r)) return null;
            if(!IsIconic(h) && DwmGetWindowAttribute(h,9,out Rect visible,16)==0)r=visible;
            return new(h,pid,p.ProcessName,title.ToString(),r,Area(Native.MonitorFromWindow(h,2)));
        }
        catch(Exception) {return null;}
    }
    public static List<WindowItem> List()
    {
        List<WindowItem> list=[];
        EnumWindows((h,_)=> { if(Inspect(h) is WindowItem row)list.Add(row);return true; },0);
        return list;
    }
    public static void Switch(WindowItem row)
    {
        GetWindowThreadProcessId(row.Handle,out int pid);
        if(pid!=row.Pid) throw new InvalidOperationException("Window closed.");
        if(IsIconic(row.Handle)) ShowWindowAsync(row.Handle,9);
        if(!Native.SetForegroundWindow(row.Handle)) throw new InvalidOperationException("Windows prevented activation.");
    }
    public static Rect Target(Rect area,Rect current,string command)
    {
        int w=area.Right-area.Left,h=area.Bottom-area.Top;
        int dx=current.Right-current.Left,dy=current.Bottom-current.Top;
        int x=area.Left,y=area.Top;
        if(command.Contains("Quarter") || command is "Top Half" or "Bottom Half")
        { h/=2; if(command.StartsWith("Bottom")) y=area.Bottom-h; }
        if(command.Contains("Quarter") || command is "Left Half" or "Right Half")
        { w/=2; if(command.Contains("Right")) x=area.Right-w; }
        if(command.Contains("Third"))
        {
            w=(int)Math.Round(w*(command.Contains("Two")?2:1)/3.0);
            if(command.StartsWith("Right")) x=area.Right-w;
            if(command.StartsWith("Middle")) x+=w;
        }
        if(command is "Center" or "Smaller" or "Larger")
        {
            double factor=command=="Smaller"?.9:command=="Larger"?1.1:1;
            int width=Math.Min(w,Math.Max(120,(int)(dx*factor))),height=Math.Min(h,Math.Max(80,(int)(dy*factor)));
            x+=(w-width)/2;y+=(h-height)/2;w=width;h=height;
        }
        return new Rect { Left=x,Top=y,Right=x+w,Bottom=y+h };
    }
    void Remember(WindowItem w)
    {
        Placement p=new() {Size=Marshal.SizeOf<Placement>()};
        if(GetWindowPlacement(w.Handle,ref p)) undo.Add((w.Handle,w.Pid,p));
    }
    static void Move(WindowItem w,Rect r)
    {
        GetWindowThreadProcessId(w.Handle,out int pid);
        if(pid!=w.Pid || (Style(w.Handle,-16)&0x40000)==0) throw new InvalidOperationException("This window cannot be resized.");
        if(IsZoomed(w.Handle)||IsIconic(w.Handle))
        {
            ShowWindowAsync(w.Handle,9);
            for(int i=0;i<15 && (IsZoomed(w.Handle)||IsIconic(w.Handle));i++)Thread.Sleep(10);
        }
        if(GetWindowRect(w.Handle,out var frame) && DwmGetWindowAttribute(w.Handle,9,out Rect visible,16)==0)
        {
            r.Left+=frame.Left-visible.Left;r.Top+=frame.Top-visible.Top;
            r.Right+=frame.Right-visible.Right;r.Bottom+=frame.Bottom-visible.Bottom;
        }
        if(!Native.SetWindowPos(w.Handle,0,r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top,0x4014))
            throw new InvalidOperationException("Windows refused the move.");
    }
    public void Apply(nint window,string command)
    {
        if(command=="Undo Layout")
        {
            if(undo.Count==0)throw new InvalidOperationException("Nothing to undo.");
            foreach(var item in undo)
            {
                GetWindowThreadProcessId(item.Handle,out int pid);
                var position=item.Position;
                if(pid==item.Pid)SetWindowPlacement(item.Handle,ref position);
            }
            undo.Clear();return;
        }
        var w=Inspect(window) ?? throw new InvalidOperationException("Select a movable window first.");
        undo.Clear();Remember(w);
        if(command is "Maximize" or "Restore") ShowWindowAsync(window,command=="Maximize"?3:9);
        else if(command.EndsWith("Monitor"))
        {
            var screens=Screens();
            if(screens.Count<2)throw new InvalidOperationException("Only one monitor is connected.");
            int from=screens.IndexOf(Native.MonitorFromWindow(window,2));
            var to=Area(screens[(from+screens.Count+(command=="Next Monitor"?1:-1))%screens.Count]);
            Move(w,FromTile(ToTile(w,0,0),to));
        }
        else Move(w,Target(w.Work,w.Bounds,command));
        Native.SetForegroundWindow(window);
    }
    static Tile ToTile(WindowItem w,int index,int screen)
    {
        var b=w.Bounds;var a=w.Work;
        double dx=a.Right-a.Left,dy=a.Bottom-a.Top;
        return new(w.Process,index,(b.Left-a.Left)/dx,(b.Top-a.Top)/dy,(b.Right-b.Left)/dx,(b.Bottom-b.Top)/dy,screen,IsZoomed(w.Handle));
    }
    public static Rect FromTile(Tile tile,Rect a)
    {
        int dx=a.Right-a.Left,dy=a.Bottom-a.Top;
        int width=Math.Clamp((int)Math.Round(tile.Width*dx),1,dx),height=Math.Clamp((int)Math.Round(tile.Height*dy),1,dy);
        int x=Math.Clamp((int)Math.Round(tile.X*dx),0,dx-width)+a.Left;
        int y=Math.Clamp((int)Math.Round(tile.Y*dy),0,dy-height)+a.Top;
        return new Rect { Left=x,Top=y,Right=x+width,Bottom=y+height };
    }
    public Layout Capture(string title)
    {
        var screens=Screens();
        var items=List().Where(w=>!IsIconic(w.Handle) && (Style(w.Handle,-16)&0x40000)!=0)
            .GroupBy(w=>w.Process).SelectMany(group=>group.Select((w,i)=>ToTile(w,i,screens.IndexOf(Native.MonitorFromWindow(w.Handle,2))))).ToArray();
        if(items.Length==0)throw new InvalidOperationException("No resizable windows found.");
        return new(Guid.NewGuid().ToString("N"),title,items);
    }
    public int Restore(Layout layout)
    {
        var screens=Screens();
        var items=List();
        undo.Clear();
        int count=0;
        foreach(var tile in layout.Tiles)
        {
            var item=items.Where(x=>x.Process==tile.Process).ElementAtOrDefault(tile.Index);
            if(item==null)continue;
            try
            {
                Remember(item);
                Move(item,FromTile(tile,Area(screens[Math.Clamp(tile.Screen,0,screens.Count-1)])));
                if(tile.Maximized) ShowWindowAsync(item.Handle,3);
                count++;
            }
            catch(InvalidOperationException) { }
        }
        return count;
    }
}
