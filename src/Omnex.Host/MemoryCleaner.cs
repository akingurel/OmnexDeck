using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Omnex.Host;

public record MemoryCleanResult(long BeforeUsedBytes,long AfterUsedBytes,int TrimmedProcesses,int SkippedProcesses);

// Only a direct command invokes this worker. Trimming working sets never closes apps;
// pages may be faulted back in immediately and overall physical use may increase.
public sealed class MemoryCleaner
{
    private readonly object sync=new();
    private readonly Func<MemoryCleanResult> worker;
    private readonly Func<long> milliseconds;
    private bool busy,hasRun;
    private long finishedAt;
    public MemoryCleaner() : this(TrimCurrentSession,()=>Environment.TickCount64) {}
    public MemoryCleaner(Func<MemoryCleanResult> worker,Func<long> milliseconds) { this.worker=worker; this.milliseconds=milliseconds; }

    // null means busy or cooling down. The cooldown starts after completion, even on failure.
    public MemoryCleanResult? TryClean() {
        lock(sync) {
            if(busy || (hasRun && milliseconds()-finishedAt<30000)) return null;
            busy=true;
        }
        try { return worker(); }
        finally { lock(sync) { finishedAt=milliseconds(); hasRun=true; busy=false; } }
    }

    public static bool CanTrim(int hostId,int hostSession,string? hostSid,int processId,int session,string? sid) =>
        processId!=hostId && session>0 && session==hostSession && !string.IsNullOrEmpty(hostSid) && string.Equals(hostSid,sid,StringComparison.Ordinal);

    private static MemoryCleanResult TrimCurrentSession() {
        const uint queryInformation=0x0400,setQuota=0x0100;
        var elapsed=Stopwatch.StartNew();
        var hostId=Environment.ProcessId;
        using var host=OpenProcess(queryInformation,false,hostId);
        if(host.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var owner=Owner(host);
        var before=UsedPhysicalBytes();
        // Enumerate once. After the budget expires, still dispose every remaining wrapper.
        // The budget is checked between processes; an individual native call is not interrupted.
        var counts=Sweep(Process.GetProcesses(),process=> {
            var id=process.Id;
            if(id==hostId) return false;
            using var handle=OpenProcess(queryInformation|setQuota,false,id);
            if(handle.IsInvalid) return false;
            // Read both identity fields from this exact process handle, not a second PID lookup.
            var candidate=Owner(handle);
            return CanTrim(hostId,owner.Session,owner.Sid,id,candidate.Session,candidate.Sid) && EmptyWorkingSet(handle);
        },()=>elapsed.Elapsed<TimeSpan.FromSeconds(8));
        return new(before,UsedPhysicalBytes(),counts.Trimmed,counts.Skipped);
    }

    internal static (int Trimmed,int Skipped) Sweep<T>(IEnumerable<T> candidates,Func<T,bool> trim,Func<bool> withinBudget) where T:IDisposable {
        int trimmed=0,skipped=0;
        foreach(var candidate in candidates) {
            using(candidate) {
                if(!withinBudget()) { skipped++; continue; }
                try { if(trim(candidate)) trimmed++; else skipped++; }
                catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or ArgumentException) { skipped++; }
            }
        }
        return (trimmed,skipped);
    }

    private static (string Sid,int Session) Owner(SafeProcessHandle process) {
        if(!OpenProcessToken(process,0x0008,out var token)) { token?.Dispose(); throw new Win32Exception(Marshal.GetLastWin32Error()); }
        using(token) {
            var user=TokenInformation(token,1); // TokenUser: SID_AND_ATTRIBUTES starts with SID pointer.
            try {
                if(!ConvertSidToStringSid(Marshal.ReadIntPtr(user),out var sidText)) throw new Win32Exception(Marshal.GetLastWin32Error());
                string sid;
                try { sid=Marshal.PtrToStringUni(sidText)??throw new InvalidOperationException("Kullanıcı kimliği okunamadı."); }
                finally { LocalFree(sidText); }
                var session=TokenInformation(token,12); // TokenSessionId: DWORD.
                try { return (sid,Marshal.ReadInt32(session)); }
                finally { Marshal.FreeHGlobal(session); }
            } finally { Marshal.FreeHGlobal(user); }
        }
    }

    private static IntPtr TokenInformation(SafeAccessTokenHandle token,int kind) {
        GetTokenInformation(token,kind,IntPtr.Zero,0,out var length);
        if(length==0 || length>65536) throw new Win32Exception(Marshal.GetLastWin32Error());
        var buffer=Marshal.AllocHGlobal((int)length);
        if(GetTokenInformation(token,kind,buffer,length,out _)) return buffer;
        var error=Marshal.GetLastWin32Error(); Marshal.FreeHGlobal(buffer); throw new Win32Exception(error);
    }

    private static long UsedPhysicalBytes() {
        var memory=new MemoryStatus { Length=(uint)Marshal.SizeOf<MemoryStatus>() };
        if(!GlobalMemoryStatusEx(ref memory)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return checked((long)(memory.TotalPhysical-memory.AvailablePhysical));
    }

    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length,Load; public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,AvailableExtended; }
    [DllImport("kernel32.dll",SetLastError=true)] private static extern SafeProcessHandle OpenProcess(uint access,[MarshalAs(UnmanagedType.Bool)] bool inherit,int processId);
    [DllImport("advapi32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetTokenInformation(SafeAccessTokenHandle token,int kind,IntPtr information,uint length,out uint returnedLength);
    [DllImport("advapi32.dll",EntryPoint="ConvertSidToStringSidW",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool ConvertSidToStringSid(IntPtr sid,out IntPtr text);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("psapi.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool EmptyWorkingSet(SafeProcessHandle process);
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
