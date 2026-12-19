using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Lumen.Windows;

/// <summary>Opt out in accessibility, remote desktop and transparency-disabled sessions.</summary>
public sealed class Glass(nint owner) : IDisposable
{
    [DllImport("user32", EntryPoint="GetWindowLongPtrW")] static extern nint GetWindowLongPtr64(nint hwnd,int index);
    [DllImport("user32", EntryPoint="GetWindowLongW")] static extern int GetWindowLong32(nint hwnd,int index);
    static nint GetWindowLongPtr(nint hwnd,int index) => nint.Size==8 ? GetWindowLongPtr64(hwnd,index) : GetWindowLong32(hwnd,index);
    [DllImport("user32")] static extern bool GetWindowRect(nint hwnd,out Native.Rect rect);
    [DllImport("user32")] static extern bool ShowWindow(nint hwnd,int state);
    // An unpainted native window avoids a second WPF render target and a synchronous
    // flush of the composition thread on every change in the number of results.
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern nint CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(nint hwnd,uint key,byte alpha,uint flags);
    [DllImport("user32")] static extern bool DestroyWindow(nint hwnd);
    nint hwnd;
    public nint Handle=>hwnd;
    bool shown;
    public void Hide()
    {
        if(shown)ShowWindow(hwnd,0);
        shown=false;
    }
    public void Show()
    {
        if(!enabled || !GetWindowRect(owner,out var r))return;
        bool topmost=(GetWindowLongPtr(owner,-20)&0x8)!=0;
        if(!topmost && (GetWindowLongPtr(hwnd,-20)&0x8)!=0)
            Native.SetWindowPos(hwnd,-2,0,0,0,0,0x13);
        Native.SetWindowPos(hwnd,owner,r.Left+shape.Margin,r.Top+shape.Margin,shape.Width,shape.Height,0x50);
        shown=true;
    }
    public void Dispose() { if(hwnd!=0)DestroyWindow(hwnd); hwnd=0; shown=false; enabled=false; shape=default; }
    [StructLayout(LayoutKind.Sequential)] struct Accent { public int State,Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct Composition { public int Attribute; public nint Buffer; public nuint Length; }
    [DllImport("user32")] static extern bool SetWindowCompositionAttribute(nint hwnd,in Composition data);
    [DllImport("user32")] static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
    [DllImport("gdi32")] static extern nint CreateRoundRectRgn(int x1,int y1,int x2,int y2,int w,int h);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("dwmapi")] static extern int DwmIsCompositionEnabled(out bool enabled);
    public static bool EnabledBySystem() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1) is 1;
    bool enabled;
    (int Width,int Height,int Margin,int Radius) shape;
    public bool Apply(bool requested,int width,int height,int margin,int radius)
    {
        if(enabled!=requested)
        {
            try
            {
                if(requested && (DwmIsCompositionEnabled(out bool compositor)!=0 || !compositor))return false;
                if(requested && hwnd==0)
                {
                    bool topmost=(GetWindowLongPtr(owner,-20)&0x8)!=0;
                    uint ex=topmost ? 0x080800A8u : 0x080800A0u;
                    hwnd=CreateWindowEx(ex,"STATIC","",0x80000000,0,0,1,1,0,0,0,0);
                    if(hwnd==0 || !SetLayeredWindowAttributes(hwnd,0,1,2)){ Dispose();return false; }
                }
                // Accent blur is a compatibility path for layered HWNDs on Windows 10 and 11.
                // The OS can reject it. Never lower opacity unless it accepted the material.
                var accent=new Accent { State=requested?4:0, Color=0x02141414 };
                int size=Marshal.SizeOf<Accent>();
                var buffer=Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent,buffer,false);
                    if(!SetWindowCompositionAttribute(hwnd,new Composition { Attribute=19,Buffer=buffer,Length=(nuint)size }))
                    {
                        if(requested)Dispose();
                        return false;
                    }
                }
                finally {Marshal.FreeHGlobal(buffer);}
                enabled=requested;
            }
            catch(EntryPointNotFoundException){ if(requested)Dispose(); return false; }
            if(!enabled) { Hide(); if(hwnd!=0)SetWindowRgn(hwnd,0,true); shape=default; }
        }
        if(enabled && shape!=(width,height,margin,radius))
        {
            nint region=CreateRoundRectRgn(0,0,width+1,height+1,radius*2,radius*2);
            if(region==0 || SetWindowRgn(hwnd,region,false)==0)
            {
                if(region!=0)DeleteObject(region);
                Apply(false,0,0,0,0);
                return false;
            }
            shape=(width,height,margin,radius);
            if(shown)Show();
        }
        return enabled;
    }
}
