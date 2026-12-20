using System.Text.Json;
using System.Text;
using Omnex.Core;

namespace Omnex.Host;
public sealed class WorkspaceConflictException : Exception { public WorkspaceConflictException():base("Profil başka bir ekranda değişti. Güncel sürümü yükleyip tekrar deneyin."){} }
public sealed class WorkspaceStore
{
    private readonly object sync=new();
    private readonly string file;
    private readonly string historyFolder;
    private WorkspaceDocument document=new();
    public event Action? Changed;
    public bool RecoveryRequired {get;private set;}
    public string? RecoveryMessage {get;private set;}
    public string? BackupWarning {get;private set;}
    public long Revision {get {lock(sync)return document.Revision;}}
    public WorkspaceStore(string folder) {
        Directory.CreateDirectory(folder);file=Path.Combine(folder,"workspace.json");historyFolder=Path.Combine(folder,"workspace-history");
        if(File.Exists(file)) {
            try {document=Load(file);Archive();return;}
            catch(Exception ex) when(ex is JsonException or ArgumentException or InvalidDataException) {PreserveCorrupt();}
        }
        var candidates=(Directory.Exists(historyFolder)?Directory.GetFiles(historyFolder,"*.json"):[])
            .Append(file+".bak").Where(File.Exists).ToArray();
        WorkspaceDocument? best=null;
        foreach(var candidate in candidates) {
            try {var recovered=Load(candidate);if(best is null||recovered.Revision>best.Revision)best=recovered;}
            catch(Exception ex) when(ex is IOException or JsonException or ArgumentException) { }
        }
        if(best is not null) {
            document=best;
            var temporary=file+".recovered-"+Guid.NewGuid().ToString("N")+".tmp";
            try {
                var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document,WorkspaceJson.Options));
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes);output.Flush(true);}
                File.Move(temporary,file,true);
            } finally {if(File.Exists(temporary))File.Delete(temporary);}
            Archive();
            RecoveryMessage="Kayıt dosyası eksik veya bozuktu; son geçerli düzen otomatik yedekten kurtarıldı ve ana kayıt onarıldı.";
        } else if(File.Exists(file)||candidates.Length>0) {
            RecoveryRequired=true;RecoveryMessage="Profil dosyası ve yedekleri okunamadı. Kayıtlar korundu; Windows'ta bir yedek açın.";
        }
    }
    private void Archive() {
        if(document.Revision<=0)return;
        string? temporary=null;
        try {
            var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document,WorkspaceJson.Options));
            var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16];
            Directory.CreateDirectory(historyFolder);
            var destination=Path.Combine(historyFolder,$"{document.Revision:D20}-{digest}.json");
            if(!File.Exists(destination)) {
                temporary=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes);output.Flush(true);}
                File.Move(temporary,destination,true);
            }
            BackupWarning=null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {BackupWarning="Düzen kaydedildi fakat sürümlü yedek oluşturulamadı: "+ex.Message;}
        finally {if(temporary is not null&&File.Exists(temporary))try{File.Delete(temporary);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){} }
    }
    private static WorkspaceDocument Load(string path) {
        if(new FileInfo(path).Length>512*1024)throw new InvalidDataException("Profil dosyası sınırı aşıyor.");
        var value=JsonSerializer.Deserialize<WorkspaceDocument>(File.ReadAllText(path),WorkspaceJson.Options)??throw new InvalidDataException();WorkspaceRules.Validate(value);return value;
    }
    private void PreserveCorrupt() {
        if(!File.Exists(file))return;
        using var input=File.OpenRead(file);
        string digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input))[..12];
        var preserved=file+".corrupt-"+digest;if(!File.Exists(preserved))File.Copy(file,preserved);
    }
    public WorkspaceDocument Read() {lock(sync)return WorkspaceJson.Clone(document);}
    public WorkspaceDocument Save(WorkspaceDocument candidate,long expectedRevision,bool allowRecovery=false) {
        WorkspaceDocument saved;
        lock(sync) {
            if(RecoveryRequired&&!allowRecovery)throw new InvalidDataException(RecoveryMessage);
            if(document.Revision!=expectedRevision)throw new WorkspaceConflictException();
            var detached=WorkspaceJson.Clone(candidate);WorkspaceRules.Validate(detached);detached.Revision=checked(document.Revision+1);detached.SchemaVersion=2;
            var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(detached,WorkspaceJson.Options));
            if(bytes.Length>512*1024)throw new ArgumentException("Toplam profil verisi 512 KB sınırını aşıyor. Kullanılmayan sayfaları azaltın.");
            var temporary=file+".tmp";
            try {
                using(var output=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None)){output.Write(bytes);output.Flush(true);}
                if(File.Exists(file)&&RecoveryMessage is null)File.Copy(file,file+".bak",true);
                File.Move(temporary,file,true);
            } finally {if(File.Exists(temporary))File.Delete(temporary);}
            document=detached;RecoveryRequired=false;RecoveryMessage=null;Archive();saved=WorkspaceJson.Clone(document);
        }
        RaiseChanged();return saved;
    }
    private void RaiseChanged() {if(Changed is {} handlers)foreach(Action handler in handlers.GetInvocationList()){try{handler();}catch{/* Already committed; UI observers cannot turn this into a failed save. */}}}
    public WorkspaceDocument ImportLegacy(string profilesJson,string selected,Dictionary<string,string> legacyApps) {
        // Build outside the store lock. Save(...,0) is the one atomic once-only migration gate.
        lock(sync){if(document.Revision!=0)throw new WorkspaceConflictException();if(RecoveryRequired)throw new InvalidDataException(RecoveryMessage);}
        using var parsed=JsonDocument.Parse(profilesJson,new JsonDocumentOptions{MaxDepth=8});
        if(parsed.RootElement.ValueKind!=JsonValueKind.Array||parsed.RootElement.GetArrayLength()>20)throw new ArgumentException("Eski profil listesi geçersiz.");
        static string Get(JsonElement e,string name,string fallback="")=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()??fallback:fallback;
        static string Clean(string value,int limit,string fallback){var clean=new string(value.Select(c=>char.IsControl(c)?' ':c).ToArray()).Trim();if(clean.Length>limit)clean=clean[..limit];return string.IsNullOrWhiteSpace(clean)?fallback:clean;}
        var imported=new WorkspaceDocument();
        foreach(var old in parsed.RootElement.EnumerateArray()) {
            if(old.ValueKind!=JsonValueKind.Object)continue;
            var p=new ProfileDefinition{Id=WorkspaceDocument.NewId(),Name=Clean(Get(old,"name"),24,"Profil"),Pages=[PageDefinition.CreateDefault()]};
            if(Get(old,"id")==selected)imported.SelectedProfileId=p.Id;
            if(old.TryGetProperty("slots",out var slots)&&slots.ValueKind==JsonValueKind.Array) {
                int i=0;foreach(var slot in slots.EnumerateArray()) {
                    if(i>=8)break;var tile=p.Pages[0].Tiles[i++];var legacyId=Get(slot,"action");
                    tile.Action=legacyId switch {
                        "app1" or "app2" or "app3" or "app4"=>legacyApps.TryGetValue(legacyId,out var path)?new(){Kind="legacyApp",Target=path}:new(),
                        "memoryClean"=>new(){Kind="memoryClean"},
                        "playPause" or "mute" or "volumeDown" or "volumeUp"=>new(){Kind="media",Target=legacyId},_=>new()
                    };
                    string fallback=legacyId switch {"mute"=>"Sessiz","volumeDown"=>"Ses −","volumeUp"=>"Ses +","playPause"=>"Oynat / Duraklat","memoryClean"=>"RAM temizliği",_=>tile.Action.Kind=="legacyApp"?Path.GetFileNameWithoutExtension(tile.Action.Target):tile.Label};
                    tile.Label=Clean(Get(slot,"label"),32,Clean(fallback,32,"Tuş"));
                    var icon=Get(slot,"icon");if(WorkspaceRules.Icons.Contains(icon))tile.Icon=icon;
                    var color=Get(slot,"palette");if(WorkspaceRules.Colors.Contains(color))tile.Color=color;
                }
            }
            imported.Profiles.Add(p);
        }
        if(imported.Profiles.Count==0)imported=WorkspaceDocument.CreateDefault();
        if(string.IsNullOrEmpty(imported.SelectedProfileId))imported.SelectedProfileId=imported.Profiles[0].Id;
        return Save(imported,0);
    }
}
