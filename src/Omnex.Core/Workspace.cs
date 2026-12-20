using System.Text.Json;
using System.Text.Json.Serialization;
using System.Diagnostics.CodeAnalysis;

namespace Omnex.Core;

public sealed class WorkspaceDocument
{
    public int SchemaVersion { get; set; } = 2;
    public long Revision { get; set; }
    public string SelectedProfileId { get; set; } = "";
    public List<ProfileDefinition> Profiles { get; set; } = [];
    public static string NewId() => Guid.NewGuid().ToString("N");
    public static WorkspaceDocument CreateDefault()
    {
        var profile = new ProfileDefinition { Id=NewId(), Name="Masaüstü", Pages=[PageDefinition.CreateDefault()] };
        return new() { SelectedProfileId=profile.Id, Profiles=[profile] };
    }
}
public sealed class ProfileDefinition
{
    public string Id { get; set; } = WorkspaceDocument.NewId();
    public string Name { get; set; } = "Profil";
    public List<PageDefinition> Pages { get; set; } = [];
}
public sealed class PageDefinition
{
    public string Id { get; set; } = WorkspaceDocument.NewId();
    public string Name { get; set; } = "Ana sayfa";
    public List<TileDefinition> Tiles { get; set; } = [];
    /// <summary>Lower-case process file names (code.exe). When one is in front on Windows, the phone shows this page. Windows Studio only.</summary>
    public List<string> AutoApps { get; set; } = [];
    public static PageDefinition CreateDefault()
    {
        // Six columns by three rows, every cell is a usable touch target on the phone.
        return new() { Tiles=[
            TileDefinition.At("Tarayıcı","globe","blue",0,0,1,1),
            TileDefinition.At("Kod","code","navy",1,0,1,1),
            TileDefinition.At("Müzik","music","navy",0,1,1,1),
            TileDefinition.At("Ekran görüntüsü","capture","blue",1,1,1,1,new(){Kind="screenshot"}),
            TileDefinition.At("Oynat / Duraklat","play","blue",2,0,4,2,new(){Kind="media",Target="playPause"}),
            TileDefinition.At("Sessiz","mute","coral",2,2,2,1,new(){Kind="media",Target="mute"}),
            TileDefinition.At("Ses −","minus","navy",4,2,1,1,new(){Kind="media",Target="volumeDown"}),
            TileDefinition.At("Ses +","plus","mint",5,2,1,1,new(){Kind="media",Target="volumeUp"})
        ] };
    }
}
public sealed class TileDefinition
{
    public string Id { get; set; } = WorkspaceDocument.NewId();
    public string Label { get; set; } = "Yeni tuş";
    public string Icon { get; set; } = "auto";
    public string Color { get; set; } = "blue";
    public int Column { get; set; }
    public int Row { get; set; }
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    public ActionDefinition Action { get; set; } = new();
    public static TileDefinition At(string label,string icon,string color,int column,int row,int width,int height,ActionDefinition? action=null)
        => new(){Label=label,Icon=icon,Color=color,Column=column,Row=row,Width=width,Height=height,Action=action??new()};
}
public sealed class ActionDefinition
{
    public string Kind { get; set; } = "none";
    public string Target { get; set; } = "";
    public int DelayMs { get; set; }
    public List<ActionDefinition> Steps { get; set; } = [];
}
public static class WorkspaceJson
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy=JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive=true, WriteIndented=true, MaxDepth=12 };
    public static readonly JsonSerializerOptions OptionsNoIndent = new(Options) { WriteIndented=false };
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value,Options),Options)!;
}
public static class WorkspaceRules
{
    public const int Columns=6, Rows=3;
    public static readonly string[] Colors=["navy","blue","coral","mint","purple","amber"];
    public static readonly string[] Icons=["auto","app","globe","code","music","capture","play","mute","minus","plus","ram","folder","keyboard","sequence","mic","next","previous"];
    public static void Validate(WorkspaceDocument document)
    {
        if(document is null) Fail("Profil verisi eksik.");
        if(document.SchemaVersion!=2) Fail("Desteklenmeyen profil sürümü.");
        if(document.Profiles is null || document.Profiles.Count is <1 or >20) Fail("1–20 profil olmalı.");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var profile in document.Profiles!) {
            if(profile is null) Fail("Boş profil verisi.");
            Id(profile.Id,ids); Text(profile.Name,24,"Profil adı");
            if(profile.Pages is null || profile.Pages.Count is <1 or >12) Fail("Her profilde 1–12 sayfa olmalı.");
            var autoApps=new HashSet<string>(StringComparer.Ordinal);
            foreach(var page in profile.Pages!) {
                if(page is null) Fail("Boş sayfa verisi.");
                Id(page.Id,ids); Text(page.Name,24,"Sayfa adı");
                if(page.AutoApps is null || page.AutoApps.Count>AutoSwitchRules.MaxAppsPerPage) Fail($"Bir sayfaya en fazla {AutoSwitchRules.MaxAppsPerPage} otomatik uygulama bağlanabilir.");
                foreach(var app in page.AutoApps!) {
                    if(!AutoSwitchRules.IsProcessName(app)) Fail("Geçersiz otomatik geçiş uygulaması.");
                    if(!autoApps.Add(app)) Fail("Bir uygulama aynı profilde yalnız bir sayfaya bağlanabilir.");
                }
                if(page.Tiles is null || page.Tiles.Count>18) Fail("Bir sayfada en fazla 18 tuş olabilir.");
                var cells=new bool[Columns,Rows];
                foreach(var tile in page.Tiles!) {
                    if(tile is null) Fail("Boş tuş verisi.");
                    Id(tile.Id,ids); Text(tile.Label,32,"Tuş adı");
                    if(tile.Column<0||tile.Row<0||tile.Width<1||tile.Height<1||tile.Width>Columns||tile.Height>Rows||tile.Column>Columns-tile.Width||tile.Row>Rows-tile.Height) Fail("Tuş sayfa sınırlarının dışında.");
                    for(int x=tile.Column;x<tile.Column+tile.Width;x++) for(int y=tile.Row;y<tile.Row+tile.Height;y++) {
                        if(cells[x,y]) Fail("Tuşlar birbiriyle çakışıyor."); cells[x,y]=true;
                    }
                    if(!Colors.Contains(tile.Color)) Fail("Geçersiz tuş rengi.");
                    if(!Icons.Contains(tile.Icon) && !(tile.Icon?.StartsWith("asset:",StringComparison.Ordinal)==true && IsId(tile.Icon[6..]))) Fail("Geçersiz simge.");
                    if(tile.Action is null) Fail("Tuş eylemi eksik.");
                    ValidateAction(tile.Action!);
                }
            }
        }
        if(!document.Profiles.Any(p=>p.Id==document.SelectedProfileId)) Fail("Seçili profil bulunamadı.");
    }
    public static void ValidateAction(ActionDefinition action,bool inSequence=false)
    {
        if(action is null) Fail("Eylem verisi eksik.");
        if(action.Target is null || action.Target.Length>2048 || action.Target.Any(char.IsControl) || action.Steps is null) Fail("Geçersiz eylem verisi.");
        if(action.Kind!="sequence" && action.Steps!.Count!=0) Fail("Yalnız çoklu eylem adımlar içerebilir.");
        switch(action.Kind) {
            case "none": if(inSequence) Fail("Çoklu eylemde boş adım olamaz."); break;
            case "app": if(!IsId(action.Target!)) Fail("Geçersiz uygulama kimliği."); break;
            case "legacyApp": if(!Path.IsPathRooted(action.Target!)||!action.Target!.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) Fail("Geçersiz eski uygulama ataması."); break;
            case "folder": if(!Path.IsPathFullyQualified(action.Target!)) Fail("Klasörün tam yolu gerekli."); break;
            case "url": if(!Uri.TryCreate(action.Target,UriKind.Absolute,out var url)||url.Scheme is not ("http" or "https")||string.IsNullOrWhiteSpace(url.Host)||!string.IsNullOrEmpty(url.UserInfo)) Fail("Yalnız http/https web adresi kullanılabilir."); break;
            case "hotkey": _=KeyGesture.Parse(action.Target!); break;
            case "media": if(!new[]{"playPause","next","previous","mute","volumeDown","volumeUp","microphone"}.Contains(action.Target)) Fail("Geçersiz medya eylemi."); break;
            case "screenshot": break;
            case "memoryClean": if(inSequence) Fail("RAM temizliği çoklu eyleme eklenemez."); break;
            case "delay": if(!inSequence||action.DelayMs is <0 or >5000) Fail("Bekleme yalnız çoklu eylemde, en fazla 5 saniye olabilir."); break;
            case "sequence":
                if(inSequence||action.Steps!.Count is <1 or >12) Fail("Çoklu eylem 1–12 adımdan oluşmalı, iç içe olmamalı.");
                int total=0; foreach(var step in action.Steps!) { if(step is null) Fail("Boş eylem adımı."); ValidateAction(step!,true); if(step!.Kind=="delay") total+=step.DelayMs; }
                if(total>30000) Fail("Toplam bekleme en fazla 30 saniye olabilir."); break;
            default: Fail("Desteklenmeyen eylem türü."); break;
        }
    }
    public static bool IsId(string? value)=>value is {Length:>0 and <=128}&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-' or '.');
    private static void Id(string value,HashSet<string> ids) { if(!IsId(value)||!ids.Add(value)) Fail("Kimlikler geçerli ve benzersiz olmalı."); }
    private static void Text(string? value,int max,string title) { if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(char.IsControl)) Fail($"{title} 1–{max} karakter olmalı."); }
    [DoesNotReturn] private static void Fail(string message)=>throw new ArgumentException(message);
}
public static class KeyGesture
{
    private static readonly Dictionary<string,ushort> Named=new(StringComparer.OrdinalIgnoreCase) {
        ["CTRL"]=0x11,["ALT"]=0x12,["SHIFT"]=0x10,["WIN"]=0x5B,["ENTER"]=0x0D,["TAB"]=9,["ESC"]=0x1B,["SPACE"]=0x20,
        ["BACKSPACE"]=8,["DELETE"]=0x2E,["INSERT"]=0x2D,["HOME"]=0x24,["END"]=0x23,["PAGEUP"]=0x21,["PAGEDOWN"]=0x22,
        ["LEFT"]=0x25,["UP"]=0x26,["RIGHT"]=0x27,["DOWN"]=0x28,["PRINTSCREEN"]=0x2C
    };
    public static ushort[] Parse(string input) {
        var parts=input.Split('+',StringSplitOptions.TrimEntries);
        if(parts.Length is <1 or >5||parts.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=parts.Length) throw new ArgumentException("Geçersiz klavye kısayolu.");
        var result=new List<ushort>();
        for(int i=0;i<parts.Length;i++) {
            var key=parts[i].ToUpperInvariant(); bool modifier=key is "CTRL" or "SHIFT" or "ALT" or "WIN";
            if((i<parts.Length-1)!=modifier) throw new ArgumentException("Kısayol değiştiricilerden ve tek bir tuştan oluşmalı (Ctrl+Shift+S).");
            if(Named.TryGetValue(key,out var code)) result.Add(code);
            else if(key.Length==1&&char.IsAsciiLetterOrDigit(key[0])) result.Add(key[0]);
            else if(key.StartsWith('F')&&int.TryParse(key[1..],out int f)&&f is >=1 and <=24) result.Add((ushort)(0x70+f-1));
            else throw new ArgumentException("Desteklenmeyen kısayol tuşu.");
        }
        return result.ToArray();
    }
}


