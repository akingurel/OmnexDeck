using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text.Json;
using Omnex.Core;

namespace Omnex.Host;
/// <summary>One-way, current-user pipe. The elevated process only publishes sensor snapshots.</summary>
public sealed class SensorBroker : IDisposable
{
    private readonly CancellationTokenSource stop=new();
    private readonly object sync=new();
    private Task? reader;
    private NamedPipeServerStream? pipe;
    private Process? child;
    private Snapshot? latest;
    private string? error;
    public Snapshot? Latest { get { lock(sync) return latest is {} value && DateTimeOffset.UtcNow-value.SampledAt<TimeSpan.FromSeconds(8)?value:null; } }
    public string? Error { get { lock(sync) return error; } }
    public async Task EnableAsync()
    {
        lock(sync) { if(reader is {IsCompleted:false}) return; error=null; }
        string name=$"OmnexDeck-Sensors-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var newPipe=new NamedPipeServerStream(name,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        try {
            var start=new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--sensor-worker"); start.ArgumentList.Add(name); start.ArgumentList.Add(Environment.ProcessId.ToString());
            var process=Process.Start(start)??throw new InvalidOperationException("Sensör okuyucusu başlatılamadı.");
            lock(sync) { pipe=newPipe; child=process; reader=ReadAsync(newPipe); }
            // Only waits for startup, never for the lifetime of the worker.
            for(int i=0;i<60&&Latest is null;i++) { if(process.HasExited) throw new InvalidOperationException("Sensör okuyucusu kapandı."); await Task.Delay(150,stop.Token); }
            if(Latest is null) throw new TimeoutException("Sensör okuyucusundan güncel veri alınamadı.");
        } catch(Exception ex) { newPipe.Dispose(); lock(sync) error="Yetkili sensör okuyucusu açılamadı: "+ex.Message; throw; }
    }
    private async Task ReadAsync(NamedPipeServerStream stream)
    {
        try {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token); timeout.CancelAfter(TimeSpan.FromSeconds(30));
            await stream.WaitForConnectionAsync(timeout.Token);
            if(!GetNamedPipeClientProcessId(stream.SafePipeHandle,out var clientPid)||child is null||clientPid!=child.Id) throw new InvalidDataException("Beklenmeyen sensör süreci.");
            using var input=new StreamReader(stream);
            while(!stop.IsCancellationRequested) {
                var line=await input.ReadLineAsync(stop.Token); if(line is null) break;
                if(line.Length>128*1024) throw new InvalidDataException("Sensör verisi sınırı aştı.");
                var value=JsonSerializer.Deserialize<Snapshot>(line,WorkspaceJson.Options);
                if(value is null||value.Sensors is null||value.Sensors.Length>512||value.SampledAt>DateTimeOffset.UtcNow.AddSeconds(5)) continue;
                lock(sync) latest=value;
            }
        } catch(Exception ex) when(ex is IOException or OperationCanceledException or JsonException or InvalidDataException) { if(!stop.IsCancellationRequested) lock(sync) error="Sensör okuyucusu bağlantısı kesildi."; }
        finally { lock(sync) latest=null; stream.Dispose(); }
    }
    public static bool IsAdministrator { get { using var identity=WindowsIdentity.GetCurrent(); return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); } }
    public static async Task RunWorkerAsync(string name,int parentId)
    {
        if(!IsAdministrator||!System.Text.RegularExpressions.Regex.IsMatch(name,$"^OmnexDeck-Sensors-{parentId}-[a-f0-9]{{32}}$")) return;
        using var parent=Process.GetProcessById(parentId);
        if(parent.SessionId!=Process.GetCurrentProcess().SessionId||parent.HasExited) return;
        using var connection=new NamedPipeClientStream(".",name,PipeDirection.Out,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await connection.ConnectAsync(timeout.Token);
        if(!GetNamedPipeServerProcessId(connection.SafePipeHandle,out var serverPid)||serverPid!=parentId) return;
        using var sensors=new Sensors(true); sensors.Start();
        using var output=new StreamWriter(connection){AutoFlush=true};
        while(!parent.HasExited&&connection.IsConnected) {
            var json=JsonSerializer.Serialize(sensors.Latest,WorkspaceJson.OptionsNoIndent);
            await output.WriteLineAsync(json); await Task.Delay(2000);
        }
    }
    public void Dispose() { stop.Cancel(); pipe?.Dispose(); child?.Dispose(); stop.Dispose(); }
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint processId);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint processId);
}
