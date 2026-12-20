using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Omnex.Core;

namespace Omnex.Host;
public sealed record ExecutionResult(bool Ok,string Message,object? Result=null);
public sealed class ActionBusyException : Exception { public ActionBusyException():base("Bir işlem sürüyor; tamamlanmasını bekleyin."){} }
public sealed class StudioActions(ApplicationCatalog catalog,AudioService audio,MediaSessions media,MemoryCleaner cleaner) : IDisposable
{
    private readonly SemaphoreSlim gate=new(1,1);
    private readonly CancellationTokenSource stop=new();
    public bool Busy => gate.CurrentCount==0;
    public async Task<ExecutionResult> ExecuteAsync(ActionDefinition action) {
        WorkspaceRules.ValidateAction(action);
        if(!await gate.WaitAsync(0)) throw new ActionBusyException();
        try {
            if(SensorBroker.IsAdministrator) throw new InvalidOperationException("Omnex ana panelini yönetici olarak değil, normal açın. Yetkili sensör okuyucusu panelden ayrıca başlatılır.");
            if(action.Kind=="sequence") {
                // Reject known-unavailable later steps before any early step can have effects.
                foreach(var step in action.Steps) {
                    if(step.Kind=="app"&&!catalog.CanLaunch(step.Target))throw new InvalidOperationException("Çoklu eylemde bir uygulama artık bulunamıyor; hiçbir adım çalıştırılmadı.");
                    if(step.Kind=="legacyApp"&&!File.Exists(step.Target))throw new InvalidOperationException("Çoklu eylemde eski uygulama bulunamıyor; hiçbir adım çalıştırılmadı.");
                    if(step.Kind=="folder"&&!Directory.Exists(step.Target))throw new InvalidOperationException("Çoklu eylemde klasör bulunamıyor; hiçbir adım çalıştırılmadı.");
                }
                for(int i=0;i<action.Steps.Count;i++) {
                    try { await RunAsync(action.Steps[i],stop.Token); }
                    catch(Exception ex) { throw new InvalidOperationException($"Çoklu eylem {i+1}. adımda durdu; önceki {i} adım tamamlandı. {ex.Message}",ex); }
                }
                return new(true,$"{action.Steps.Count} adım tamamlandı.");
            }
            return await RunAsync(action,stop.Token);
        } finally { gate.Release(); }
    }
    private async Task<ExecutionResult> RunAsync(ActionDefinition action,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        switch(action.Kind) {
            case "none": throw new InvalidOperationException("Bu tuşa henüz eylem atanmadı.");
            case "app": catalog.Launch(action.Target); return new(true,"Uygulamaya açma isteği gönderildi.");
            case "legacyApp":
                if(!File.Exists(action.Target)) throw new FileNotFoundException("Eski uygulama artık bulunamıyor; listeden yeniden seçin.");
                Process.Start(new ProcessStartInfo(action.Target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(action.Target)??""}); return new(true,"Uygulamaya açma isteği gönderildi.");
            case "folder":
                if(!Directory.Exists(action.Target)) throw new DirectoryNotFoundException("Klasör artık bulunamıyor.");
                Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=false,ArgumentList={action.Target}});return new(true,"Klasör açıldı.");
            case "url": Process.Start(new ProcessStartInfo(action.Target){UseShellExecute=true});return new(true,"Web adresi tarayıcıya gönderildi.");
            case "hotkey": SendKeys(KeyGesture.Parse(action.Target));return new(true,"Klavye kısayolu gönderildi.");
            case "screenshot":
                var bounds=SystemInformation.VirtualScreen; using(var image=new Bitmap(bounds.Width,bounds.Height)) {
                    using(var graphics=Graphics.FromImage(image)) graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
                    var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"OmnexDeck");Directory.CreateDirectory(folder);
                    var path=Path.Combine(folder,$"Ekran-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");image.Save(path,ImageFormat.Png);
                    return new(true,"Ekran görüntüsü Resimler / OmnexDeck klasörüne kaydedildi.");
                }
            case "delay": await Task.Delay(action.DelayMs,token);return new(true,"Bekleme tamamlandı.");
            case "memoryClean":
                var result=await Task.Run(cleaner.TryClean,token);if(result is null) throw new ActionBusyException();return new(true,"RAM işlemi tamamlandı.",result);
            case "media":
                var state=audio.Read();
                switch(action.Target) {
                    case "mute": audio.SetMute(!(state.Muted??throw new InvalidOperationException("Ses aygıtı yok.")));break;
                    case "microphone": audio.SetMicrophoneMute(!(state.MicrophoneMuted??throw new InvalidOperationException("Mikrofon bulunamadı.")));break;
                    case "volumeUp": audio.SetVolume(Math.Clamp((state.Volume??throw new InvalidOperationException("Ses aygıtı yok."))+5,0,100));break;
                    case "volumeDown": audio.SetVolume(Math.Clamp((state.Volume??throw new InvalidOperationException("Ses aygıtı yok."))-5,0,100));break;
                    default:
                        if(!await media.CommandAsync(action.Target)) SendKeys([action.Target switch {"next"=>(ushort)0xB0,"previous"=>(ushort)0xB1,_=>(ushort)0xB3}]);break;
                }
                return new(true,"Medya komutu gönderildi.");
            default: throw new ArgumentException("Desteklenmeyen eylem.");
        }
    }
    private static void SendKeys(ushort[] keys) {
        var inputs=keys.Select(k=>new Input{Type=1,Data=new InputUnion{Keyboard=new KeyboardInput{VirtualKey=k}}})
            .Concat(keys.Reverse().Select(k=>new Input{Type=1,Data=new InputUnion{Keyboard=new KeyboardInput{VirtualKey=k,Flags=2}}})).ToArray();
        if(SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<Input>())!=inputs.Length) {
            var release=keys.Reverse().Select(k=>new Input{Type=1,Data=new InputUnion{Keyboard=new KeyboardInput{VirtualKey=k,Flags=2}}}).ToArray();SendInput((uint)release.Length,release,Marshal.SizeOf<Input>());
            throw new InvalidOperationException("Windows kısayolu gönderemedi. Hedef uygulamanın yetkisini kontrol edin.");
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type;public InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)]public KeyboardInput Keyboard;[FieldOffset(0)]public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort VirtualKey,Scan;public uint Flags,Time;public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X,Y;public uint MouseData,Flags,Time;public UIntPtr Extra; }
    [DllImport("user32.dll",SetLastError=true)] private static extern uint SendInput(uint count,Input[] inputs,int size);
    public void Dispose() { stop.Cancel(); /* Running actions own their gate until completion. */ }
}
