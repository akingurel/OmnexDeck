using Omnex.Core;

namespace Omnex.Host;
public sealed record HistoryPoint(DateTimeOffset SampledAt,float? CpuLoad,float? GpuLoad,float? MemoryLoad,float? CpuTemp,float? GpuTemp);
public sealed class StudioServices : IDisposable
{
    public WorkspaceStore Store {get;}
    public ApplicationCatalog Catalog {get;}
    public AssetStore Assets {get;}
    public AudioService Audio {get;}=new();
    public MediaSessions Media {get;}=new();
    public StudioActions Executor {get;}
    public SpotifyClient Spotify {get;}
    public string SpotifyImageFolder {get;}
    private readonly Sensors sensors;
    private readonly Actions legacy;
    private readonly CancellationTokenSource stop=new();
    private readonly object sync=new();
    private readonly Queue<HistoryPoint> history=new();
    private AudioSnapshot audio=new(null,null,null,[],"Ses bilgisi hazırlanıyor.");
    private MediaSnapshot media=new(null,null,null,false,false,null);
    private Task? loop;
    private readonly ForegroundTracker foreground=new();
    public StudioServices(string folder,Sensors sensors,Actions legacy) {
        this.sensors=sensors;this.legacy=legacy;Store=new(folder);Catalog=new(folder);Assets=new(folder);Executor=new(Catalog,Audio,Media,new MemoryCleaner());
        var spotifyHttp=new HttpClient { Timeout=TimeSpan.FromSeconds(12) };
        Spotify=new(spotifyHttp,new SpotifyTokenStore(folder,
            b=>System.Security.Cryptography.ProtectedData.Protect(b,null,System.Security.Cryptography.DataProtectionScope.CurrentUser),
            b=>System.Security.Cryptography.ProtectedData.Unprotect(b,null,System.Security.Cryptography.DataProtectionScope.CurrentUser)));
        SpotifyImageFolder=Path.Combine(folder,"spotify-images");
    }
    public void Start() {
        _=Catalog.RefreshAsync(stop.Token).ContinueWith(t=>{_ = t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        loop=Task.Run(async()=>{
            while(!stop.IsCancellationRequested) {
                try {
                    var a=Audio.Read();var m=await Media.ReadAsync();var snapshot=sensors.Latest;
                    lock(sync) {
                        audio=a;media=m;
                        if(snapshot.SampledAt!=DateTimeOffset.MinValue&&(history.Count==0||history.Last().SampledAt!=snapshot.SampledAt)) {
                            float? Find(string kind,string unit)=>snapshot.Sensors.FirstOrDefault(x=>x.Kind.StartsWith(kind,StringComparison.OrdinalIgnoreCase)&&x.Unit==unit&&x.Value.HasValue)?.Value;
                            float? Temp(string kind)=>PrimaryTemperature.Select(kind,snapshot.Sensors.Where(x=>x.Kind.StartsWith(kind,StringComparison.OrdinalIgnoreCase)&&x.Unit=="°C").Select(x=>(x.Name,x.Value)));
                            history.Enqueue(new(snapshot.SampledAt,snapshot.CpuLoad,Find("Gpu","%"),snapshot.MemoryLoad,Temp("Cpu"),Temp("Gpu")));while(history.Count>300)history.Dequeue();
                        }
                    }
                } catch(Exception ex) {lock(sync) audio=new(null,null,null,[],"Sistem bilgisi alınamadı: "+ex.GetType().Name);}
                try {await Task.Delay(2000,stop.Token);}catch(OperationCanceledException){break;}
            }
        });
    }
    public (AudioSnapshot Audio,MediaSnapshot Media,HistoryPoint[] History) Snapshot() {lock(sync)return(audio,media,history.ToArray());}
    public object Status() {
        var s=sensors.Latest;var additional=Snapshot();
        return new {s.SampledAt,s.Computer,s.CpuLoad,s.MemoryLoad,s.Sensors,s.Warning,sampleAgeSeconds=(DateTimeOffset.UtcNow-s.SampledAt).TotalSeconds,workspaceRevision=Store.Revision,audio=additional.Audio,media=additional.Media,history=additional.History,sensorElevated=sensors.ElevatedReader,autoPages=AutoPages(),spotify=Spotify.Connected,spotifyScopes=Spotify.ScopesComplete,spotifyRunning=SpotifyRunning()};
    }
    /// <summary>Stable integration key for an installed app (not the tile's label). Only Spotify has a phone page today.</summary>
    public static string? PanelFor(InstalledApplication app)=>
        app.Target.Contains("spotify",StringComparison.OrdinalIgnoreCase)||app.Name.Equals("Spotify",StringComparison.OrdinalIgnoreCase)||app.Name.StartsWith("Spotify ",StringComparison.OrdinalIgnoreCase)?"spotify":null;
    private static bool SpotifyRunning() {
        var processes=System.Diagnostics.Process.GetProcessesByName("Spotify");
        try { return processes.Length>0; } finally { foreach(var p in processes) p.Dispose(); }
    }
    /// <summary>Opens Spotify via its catalog entry; falls back to the registered spotify: protocol. Fixed target, no phone input.</summary>
    public void LaunchSpotify() {
        if(Catalog.Items.FirstOrDefault(a=>PanelFor(a)=="spotify"&&Catalog.CanLaunch(a.Id)) is { } app) { Catalog.Launch(app.Id); return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("spotify:") { UseShellExecute=true })?.Dispose();
    }
    /// <summary>Page ids mapped to the current foreground app. Only page ids leave the PC; the app name is never sent.</summary>
    public string[] AutoPages() {
        var document=Store.Read();
        var mapped=document.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.AutoApps).ToHashSet(StringComparer.Ordinal);
        if(mapped.Count==0) return [];
        string? raw; try { raw=ForegroundApp.ProcessName(); } catch(Exception) { raw=null; }
        lock(foreground) return AutoSwitchRules.PagesFor(document,foreground.Observe(raw,mapped,IsRunning));
    }
    private static bool HasPages(WorkspaceDocument d)=>d.Profiles is { } list&&list.All(p=>p?.Pages is not null&&p.Pages.All(x=>x is not null));
    private static bool IsRunning(string exe) {
        var processes=System.Diagnostics.Process.GetProcessesByName(exe[..^4]);
        try { return processes.Length>0; } finally { foreach(var p in processes) p.Dispose(); }
    }
    public WorkspaceDocument Save(WorkspaceDocument document,long revision,bool fromPhone=false) {
        if(fromPhone&&HasPages(document)) RemoteEditPolicy.KeepHostOnly(document,Store.Read()); // malformed input is left to Validate
        WorkspaceRules.Validate(document);
        if(fromPhone) RemoteEditPolicy.Validate(document,Store.Read());
        // A phone may retain an imported binding but cannot introduce a new executable path.
        var approved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var id in Actions.SlotIds) if(legacy.PathFor(id) is {} path) approved.Add(path);
        foreach(var action in AllActions(Store.Read())) if(action.Kind=="legacyApp")approved.Add(action.Target);
        foreach(var action in AllActions(document)) if(action.Kind=="legacyApp"&&!approved.Contains(action.Target))throw new ArgumentException("Uygulamayı uygulama listesinden seçin.");
        foreach(var tile in document.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles)) if(tile.Icon.StartsWith("asset:")&&Assets.FileFor(tile.Icon[6..]) is null)throw new ArgumentException("Özel simge bulunamadı.");
        return Store.Save(document,revision,allowRecovery:!fromPhone);
    }
    public WorkspaceDocument PrepareRestore(WorkspaceDocument document,out string[] clearedTiles) {
        var clone=WorkspaceJson.Clone(document);var approved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var id in Actions.SlotIds)if(legacy.PathFor(id) is {} path)approved.Add(path);
        foreach(var action in AllActions(Store.Read()))if(action.Kind=="legacyApp")approved.Add(action.Target);
        var changed=new List<string>();
        foreach(var tile in clone.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles)) {
            var steps=tile.Action.Kind=="sequence"?tile.Action.Steps:[tile.Action];
            if(steps.Any(a=>a.Kind=="legacyApp"&&!approved.Contains(a.Target))) {tile.Action=new();changed.Add(tile.Label);}
        }
        clearedTiles=changed.ToArray();return clone;
    }
    private static IEnumerable<ActionDefinition> AllActions(WorkspaceDocument doc)=>doc.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles).SelectMany(t=>t.Action.Kind=="sequence"?t.Action.Steps.Append(t.Action):[t.Action]);
    public WorkspaceDocument Import(string profiles,string selected)=>Store.ImportLegacy(profiles,selected,Actions.SlotIds.Where(id=>legacy.PathFor(id)!=null).ToDictionary(id=>id,id=>legacy.PathFor(id)!));
    public string? IconFile(string id)=>Assets.FileFor(id)??Catalog.IconFile(id);
    public async Task<ExecutionResult> SystemAction(string action,SystemActionRequest request) {
        if(SensorBroker.IsAdministrator)throw new InvalidOperationException("Ana paneli normal yetkiyle açın.");
        switch(action) {
            case "volume": if(request.Value is not {} volume||!float.IsFinite(volume))throw new ArgumentException("Ses seviyesi gerekli.");Audio.SetVolume(volume);break;
            case "mute": Audio.SetMute(request.Enabled??throw new ArgumentException("Sessiz durumu gerekli."));break;
            case "microphone": Audio.SetMicrophoneMute(request.Enabled??throw new ArgumentException("Mikrofon durumu gerekli."));break;
            case "output": Audio.SetOutput(request.DeviceId??throw new ArgumentException("Ses aygıtı gerekli."));break;
            case "media": return await Executor.ExecuteAsync(new(){Kind="media",Target=request.Command??""});
            case "memoryClean": return await Executor.ExecuteAsync(new(){Kind="memoryClean"});
            default:throw new ArgumentException("Bilinmeyen sistem eylemi.");
        }
        return new(true,"Ayar uygulandı.");
    }
    public void Dispose() {stop.Cancel();Executor.Dispose();Catalog.Dispose();Audio.Dispose();Media.Dispose();}
}
public sealed class SystemActionRequest {public float? Value{get;set;}public bool? Enabled{get;set;}public string? DeviceId{get;set;}public string? Command{get;set;}}


