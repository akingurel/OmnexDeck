using System.Diagnostics;
using System.Text.RegularExpressions;
namespace Omnex.Host;
public sealed class UsbBridge
{
    private readonly string adb;
    public UsbBridge() {
        var candidates=new[] { Path.Combine(AppContext.BaseDirectory,"platform-tools","adb.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk","platform-tools","adb.exe") };
        adb=candidates.FirstOrDefault(File.Exists)??"";
    }
    public async Task<UsbDevice[]> Devices() {
        var output=await Run("devices","-l");
        return output.Split('\n').Select(line=>line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries))
            .Where(parts=>parts.Length>=2 && parts[1]=="device" && ValidSerial(parts[0]))
            .Select(parts=>new UsbDevice(parts[0],parts.FirstOrDefault(p=>p.StartsWith("model:",StringComparison.Ordinal))?[6..]??"Android")).ToArray();
    }
    public async Task Connect(UsbDevice device) {
        if(!ValidSerial(device.Serial)) throw new ArgumentException("Fiziksel USB cihazı seçin.");
        await Run("-s",device.Serial,"reverse",$"tcp:{DeckServer.Port}",$"tcp:{DeckServer.Port}");
    }
    public async Task<bool> IsReversed(UsbDevice device) {
        if(!ValidSerial(device.Serial)) return false;
        return UsbAutoPolicy.HasReverse(await Run("-s",device.Serial,"reverse","--list"),DeckServer.Port);
    }
    private static bool ValidSerial(string serial)=>Regex.IsMatch(serial,"^[A-Za-z0-9_-]{4,64}$") && !serial.StartsWith("emulator-",StringComparison.Ordinal);
    private async Task<string> Run(params string[] arguments) {
        if(adb.Length==0) throw new FileNotFoundException("ADB bulunamadı. EXE'nin yanındaki platform-tools klasörünü koruyun.");
        var info=new ProcessStartInfo(adb) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
        foreach(var argument in arguments) info.ArgumentList.Add(argument);
        using var process=Process.Start(info)??throw new InvalidOperationException("ADB başlatılamadı.");
        var output=process.StandardOutput.ReadToEndAsync(); var error=process.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch(OperationCanceledException) { process.Kill(); throw new TimeoutException("USB bağlantısı zaman aşımına uğradı."); }
        var errorText=await error.ConfigureAwait(false); var text=await output.ConfigureAwait(false);
        if(process.ExitCode!=0) throw new InvalidOperationException("USB: "+errorText.Trim());
        return text;
    }
}
