using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Omnex.Host;
public record DeckAction(string Id,string Label,bool Enabled);
public sealed class Actions
{
    private readonly string file;
    private readonly object sync=new();
    public static readonly string[] SlotIds=["app1","app2","app3","app4"];
    private Dictionary<string,string> apps=new();
    public Actions(string folder) {
        file=Path.Combine(folder,"apps.json");
        if(File.Exists(file)) { try { apps=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(file))??new(); } catch(JsonException) {} }
    }
    public void Set(string id,string path) {
        if(!SlotIds.Contains(id) || !File.Exists(path) || !string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Mevcut bir EXE seçin.");
        lock(sync) { var updated=new Dictionary<string,string>(apps) { [id]=Path.GetFullPath(path) }; Save(updated); }
    }
    public void Clear(string id) {
        if(!SlotIds.Contains(id)) throw new ArgumentException("Geçersiz uygulama yuvası.");
        lock(sync) { var updated=new Dictionary<string,string>(apps); updated.Remove(id); Save(updated); }
    }
    public string? PathFor(string id) { lock(sync) return apps.GetValueOrDefault(id); }
    private void Save(Dictionary<string,string> updated) {
        var temporary=file+".tmp";
        File.WriteAllText(temporary,JsonSerializer.Serialize(updated));
        File.Move(temporary,file,true); apps=updated;
    }
    public DeckAction[] List() { lock(sync) return [new("volumeDown","Ses −",true),new("volumeUp","Ses +",true),new("mute","Sessiz",true),new("playPause","Oynat / Duraklat",true),..SlotIds.Select(Slot),new("memoryClean","RAM’i temizle",true)]; }
    private DeckAction Slot(string id) => apps.TryGetValue(id,out var path)&&File.Exists(path)&&string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)?new(id,Path.GetFileNameWithoutExtension(path),true):new(id,$"Kısayol {id[^1]} · seçilmedi",false);
    public bool Known(string id)=>List().Any(x=>x.Id==id && x.Enabled);
    public void Run(string id) {
        byte key=id switch { "volumeDown"=>0xAE,"volumeUp"=>0xAF,"mute"=>0xAD,"playPause"=>0xB3,_=>0 };
        if(key!=0) { keybd_event(key,0,0,UIntPtr.Zero); keybd_event(key,0,2,UIntPtr.Zero); return; }
        lock(sync) {
            if(!SlotIds.Contains(id) || !apps.TryGetValue(id,out var path) || !File.Exists(path) || !string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Buton yapılandırılmamış.");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)??"" });
        }
    }
    [DllImport("user32.dll")] private static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
}
