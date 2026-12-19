using Lumen.Windows;
using Lumen.Core;
static class WindowChecks
{
    public static void Run(Action<bool,string> check)
    {
        var area=new Native.Rect { Left=-1920,Right=0,Top=0,Bottom=1040 };
        var left=WindowsManager.Target(area,area,"Left Half");
        var third=WindowsManager.Target(area,area,"Middle Third");
        var quarter=WindowsManager.Target(area,area,"Bottom Right Quarter");
        check(left.Left==-1920 && left.Right==-960 && third.Left==-1280 && third.Right==-640 &&
            quarter.Top==520 && quarter.Left==-960,"window work areas on negative monitor");
        var restored=WindowsManager.FromTile(new("Demo",0,.5,.5,.5,.5,0,false),area);
        check(restored.Left==quarter.Left && restored.Top==quarter.Top,"relative layout restoration");
        check(Search.Rank(SystemTools.Commands(),"wifi",new(),default)[0].Item.Title=="WiFi Settings","wifi command");
        check(!AutoClose.Eligible(Environment.ProcessPath!) && !AutoClose.Eligible(Path.Combine(Environment.SystemDirectory,"explorer.exe")),"auto quit exclusions");
        void Blocked(Action action,string label)
        {
            try{action();check(false,label);}catch(Exception e) when(e is InvalidOperationException or FormatException){check(true,label);}
        }
        Blocked(()=>SystemTools.PowerAction("not-a-valid-power-command",false),"unconfirmed power blocked");
        Blocked(()=>SystemTools.Close(new(-1,"mock",0,0,TimeSpan.Zero,null),true,false),"unconfirmed process action blocked");
        Blocked(()=>SystemTools.PackageArgs("install","demo",true,true),"offline WinGet blocked");
        Blocked(()=>SystemTools.PackageArgs("upgrade","demo --extra",false,true),"package ID validation");
        check(SystemTools.PackageArgs("install","Demo.App",false,true).SequenceEqual(["install","--id","Demo.App","--exact","--source","winget","--interactive"]),"reviewed argument vector");
    }
}
