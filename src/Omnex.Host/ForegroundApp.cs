using System.Runtime.InteropServices;
using System.Text;
namespace Omnex.Host;

/// <summary>Reads the process file name of the window in front. Read-only; no hooks, no injection.</summary>
public static class ForegroundApp
{
    public static string? ProcessName() {
        var window=GetForegroundWindow(); if(window==IntPtr.Zero) return null;
        GetWindowThreadProcessId(window,out uint pid); return pid==0?null:ProcessName(pid);
    }
    public static string? ProcessName(uint pid) {
        var handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(handle==IntPtr.Zero) return null;
        try {
            var buffer=new StringBuilder(1024); int size=buffer.Capacity;
            return QueryFullProcessImageName(handle,0,buffer,ref size)?Path.GetFileName(buffer.ToString()):null;
        } finally { CloseHandle(handle); }
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
