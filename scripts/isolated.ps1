# Put UI regression windows on a disposable, non-input Win32 desktop.
# Never switch the interactive desktop. These runs cannot qualify presentation latency.
param([Parameter(Mandatory=$true)] [string]$exe,[Parameter(Mandatory=$true)] [string]$arguments)
$ErrorActionPreference='Stop'
$env:LIB=''
if(!$env:LUMEN_TEST_HOME -or $arguments -notmatch '^--(probe|gallery|smoke)( [0-9a-zA-Z_.-]+)*$'){throw "Expected an isolated UI fixture"}
if (!('LumenTestDesktop' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class LumenTestDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Startup {
        public int size;
        public string reserved, desktop, title;
        public int x, y, width, height, xChars, yChars, attr, flags;
        public short show, reservedLen;
        public IntPtr reservedPtr, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr process, thread; public int pid,tid; }
    [DllImport("user32", SetLastError=true,CharSet=CharSet.Unicode)] static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr sa);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32", SetLastError=true,CharSet=CharSet.Unicode)] static extern bool CreateProcess(string file,string cmd,IntPtr ps,IntPtr ts,bool inherit,uint flags,IntPtr env,string current,ref Startup startup,out ProcessInfo result);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr h,out int code);
    public static void Run(string path,string args) {
        var start = new Startup {size=Marshal.SizeOf(typeof(Startup)), desktop="LumenTest"+Guid.NewGuid().ToString("N")};
        var desk=CreateDesktop(start.desktop,IntPtr.Zero,IntPtr.Zero,0,0x00c7,IntPtr.Zero);
        if(desk==IntPtr.Zero) throw new Win32Exception();
        try {
            ProcessInfo pi;
            if(!CreateProcess(path,"\""+path+"\" "+args,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,null,ref start,out pi)) throw new Win32Exception();
            CloseHandle(pi.thread);
            try {
                if(WaitForSingleObject(pi.process,3600000)!=0) throw new TimeoutException();
                int code;
                if(!GetExitCodeProcess(pi.process,out code) || code!=0)throw new Exception("UI test exited with "+code);
            }
            finally { CloseHandle(pi.process); }
        }
        finally { CloseDesktop(desk); }
    }
}
'@
}
$env:LUMEN_ISOLATED_TEST='1'
try { [LumenTestDesktop]::Run((Resolve-Path -LiteralPath $exe).Path,$arguments) }
finally { Remove-Item Env:LUMEN_ISOLATED_TEST }
