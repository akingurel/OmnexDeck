using LibreHardwareMonitor.Hardware;
using Omnex.Core;
using System.Runtime.InteropServices;

namespace Omnex.Host;

public record Reading(string Id,string Hardware,string Kind,string Name,string Unit,float? Value);
public record Snapshot(DateTimeOffset SampledAt,string Computer,float? CpuLoad,float? MemoryLoad,Reading[] Sensors,string? Warning);

public sealed class Sensors(bool privilegedWorker=false) : IDisposable
{
    private readonly Computer computer=new() { IsCpuEnabled=privilegedWorker||SensorBroker.IsAdministrator,IsGpuEnabled=true,IsMemoryEnabled=true,IsMotherboardEnabled=false,IsStorageEnabled=false,IsNetworkEnabled=false };
    private readonly CancellationTokenSource stop=new();
    private SensorBroker? broker;
    public bool ElevatedReader => privilegedWorker || broker?.Latest is not null;
    public Task EnableElevatedAsync() { broker ??= new SensorBroker(); return broker.EnableAsync(); }
    private readonly object sync=new();
    private Snapshot latest=new(DateTimeOffset.MinValue,Environment.MachineName,null,null,[],"Sensörler hazırlanıyor.");
    private Task? loop;
    private ulong previousIdle,previousTotal;
    public Snapshot Latest { get { var remote=broker?.Latest; if(remote is not null) return remote; lock(sync) return latest; } }
    public void Start() => loop=Task.Run(async()=> {
        string? openingError=null;
        try { computer.Open(); } catch(Exception ex) { openingError="Bazı sensörler açılamadı: "+ex.GetType().Name; }
        while(!stop.IsCancellationRequested) {
            var values=new List<Reading>(); string? warning=openingError;
            foreach(var hardware in computer.Hardware) {
                try { Read(hardware,values); } catch(Exception ex) { warning="Bazı sensörler okunamadı: "+ex.GetType().Name; }
            }
            if(!values.Any(x=>x.Kind=="Cpu" && x.Unit=="°C" && x.Value.HasValue)) warning="CPU sıcaklığına erişilemiyor. Donanım, izin veya sensör sürücüsü desteği gerekli olabilir.";
            var sample=new Snapshot(DateTimeOffset.UtcNow,Environment.MachineName,CpuLoad(),MemoryLoad(),values.ToArray(),warning);
            lock(sync) latest=sample;
            try { await Task.Delay(2000,stop.Token); } catch(OperationCanceledException) { break; }
        }
        computer.Close();
    });
    private static void Read(IHardware hardware,List<Reading> values) {
        hardware.Update();
        foreach(var sensor in hardware.Sensors) {
            string? unit=sensor.SensorType switch { SensorType.Temperature=>"°C",SensorType.Load=>"%",SensorType.Fan=>"RPM",_=>null };
            if(unit!=null) values.Add(new(sensor.Identifier.ToString(),hardware.Name,hardware.HardwareType.ToString(),sensor.Name,unit,unit=="°C"?Omnex.Core.SensorValue.Temperature(sensor.Value):Omnex.Core.SensorValue.Clean(sensor.Value)));
        }
        foreach(var sub in hardware.SubHardware) Read(sub,values);
    }
    private float? CpuLoad() {
        if(!GetSystemTimes(out var idle,out var kernel,out var user)) return null;
        ulong total=kernel+user; var delta=total-previousTotal; var idleDelta=idle-previousIdle; bool first=previousTotal==0;
        previousTotal=total; previousIdle=idle;
        return first||delta==0?null:(float)Math.Clamp(100.0*(delta-idleDelta)/delta,0,100);
    }
    private static float? MemoryLoad() { var state=new MemoryStatus { Length=(uint)Marshal.SizeOf<MemoryStatus>() }; return GlobalMemoryStatusEx(ref state)?state.Load:null; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length,Load; public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,AvailableExtended; }
    public void Dispose() { broker?.Dispose(); stop.Cancel(); if(loop!=null) { try { loop.Wait(TimeSpan.FromSeconds(5)); } catch(AggregateException) {} } stop.Dispose(); }
}


