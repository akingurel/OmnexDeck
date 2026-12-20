using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using Omnex.Core;

namespace Omnex.Host;
public sealed class AssetStore
{
    private readonly string folder;
    public AssetStore(string dataFolder) { folder=Path.Combine(dataFolder,"assets"); Directory.CreateDirectory(folder); }
    public string? FileFor(string id) { if(!WorkspaceRules.IsId(id)) return null; var path=Path.Combine(folder,id+".png"); return File.Exists(path)?path:null; }
    public string Import(string path) {
        if(new FileInfo(path).Length>5*1024*1024) throw new ArgumentException("Simge dosyası en fazla 5 MB olabilir.");
        using var source=Image.FromFile(path); if(source.Width>4096||source.Height>4096) throw new ArgumentException("Simge en fazla 4096×4096 olabilir.");
        using var bitmap=new Bitmap(128,128); using(var g=Graphics.FromImage(bitmap)) { g.Clear(Color.Transparent); g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; float scale=Math.Min(128f/source.Width,128f/source.Height); var w=source.Width*scale;var h=source.Height*scale;g.DrawImage(source,(128-w)/2,(128-h)/2,w,h); }
        using var stream=new MemoryStream();bitmap.Save(stream,ImageFormat.Png);return Put(stream.ToArray());
    }
    private string Put(byte[] data) { var id=Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(); var path=Path.Combine(folder,id+".png"); if(!File.Exists(path)) File.WriteAllBytes(path,data); return id; }
    public void Export(string destination,WorkspaceDocument document) {
        WorkspaceRules.Validate(document); var assets=new Dictionary<string,string>();
        foreach(var id in document.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles).Select(t=>t.Icon).Where(i=>i.StartsWith("asset:")).Select(i=>i[6..]).Distinct()) {
            var path=FileFor(id)??throw new InvalidDataException("Özel simge bulunamadı: "+id); assets[id]=Convert.ToBase64String(File.ReadAllBytes(path));
        }
        var package=new DeckBackup(1,document,assets); var json=JsonSerializer.Serialize(package,WorkspaceJson.Options);
        if(System.Text.Encoding.UTF8.GetByteCount(json)>16*1024*1024) throw new InvalidDataException("Yedek boyutu 16 MB sınırını aşıyor.");
        File.WriteAllText(destination,json);
    }
    public WorkspaceDocument ReadBackup(string source) {
        if(new FileInfo(source).Length>16*1024*1024) throw new InvalidDataException("Yedek en fazla 16 MB olabilir.");
        var backup=JsonSerializer.Deserialize<DeckBackup>(File.ReadAllText(source),WorkspaceJson.Options)??throw new InvalidDataException("Geçersiz yedek.");
        if(backup.FormatVersion!=1||backup.Document is null||backup.Assets is null||backup.Assets.Count>256) throw new InvalidDataException("Desteklenmeyen yedek.");
        WorkspaceRules.Validate(backup.Document);
        var staged=new Dictionary<string,byte[]>();
        foreach(var (id,encoded) in backup.Assets) {
            var bytes=Convert.FromBase64String(encoded); if(bytes.Length>128*1024||id!=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()) throw new InvalidDataException("Simge bütünlüğü doğrulanamadı.");
            using var stream=new MemoryStream(bytes); using var image=Image.FromStream(stream); if(image.Width>256||image.Height>256||image.RawFormat.Guid!=ImageFormat.Png.Guid) throw new InvalidDataException("Geçersiz simge boyutu/biçimi."); staged[id]=bytes;
        }
        foreach(var icon in backup.Document.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles).Select(t=>t.Icon).Where(i=>i.StartsWith("asset:"))) if(!staged.ContainsKey(icon[6..])&&FileFor(icon[6..]) is null) throw new InvalidDataException("Yedekte özel simge eksik.");
        foreach(var bytes in staged.Values) Put(bytes);
        return backup.Document;
    }
}
public sealed record DeckBackup(int FormatVersion,WorkspaceDocument Document,Dictionary<string,string> Assets);
