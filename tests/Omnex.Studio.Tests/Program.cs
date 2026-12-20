using Omnex.Core;
using Omnex.Host;
using System.Text.Json;
int passed=0;
void Check(string name,Action test) { try { test(); passed++; Console.WriteLine("PASS "+name); } catch(Exception e) { Console.Error.WriteLine("FAIL "+name+": "+e.Message); Environment.Exit(1); } }
void Assert(bool value,string message="Assertion failed") { if(!value) throw new Exception(message); }
void Invalid(Action change) { try { change(); } catch(ArgumentException) { return; } throw new Exception("Expected rejection"); }
WorkspaceDocument Sample()=>WorkspaceDocument.CreateDefault();
Check("Persistent path uses Windows profile instead of redirected launcher data",()=>{
    var home=@"C:\Users\OmnexTestUser";
    var expected=Path.Combine(home,"AppData","Local","OmnexDeck");
    Assert(UserDataPath.Resolve(home,@"%USERPROFILE%\AppData\Local")==expected);
    Assert(UserDataPath.Resolve(home,Path.Combine(home,"AppData","Local","Packages","launcher","AC","#!sandbox.test"))==expected);
    Assert(UserDataPath.Resolve(home,null)==expected);
});
Check("Registered relocated local data directory remains stable",()=>{
    var home=@"C:\Users\OmnexTestUser";var relocated=Path.Combine(home,"RelocatedData");
    Assert(UserDataPath.Resolve(home,relocated)==Path.Combine(relocated,"OmnexDeck"));
});
Check("Temporary profile fails closed instead of creating a second workspace",()=>{
    try {UserDataPath.Resolve(@"C:\Packages\AC\#!sandbox.test",null);throw new Exception("Temporary profile accepted");}
    catch(InvalidOperationException) { }
});
Check("USB auto: remembered phone only, never a stranger",()=>{
    var venus=new UsbDevice("0123456789000001","Venus_E3"); var other=new UsbDevice("ABCD1234","Pixel_7");
    Assert(UsbAutoPolicy.Choose([other,venus],venus.Serial)==venus);
    Assert(UsbAutoPolicy.Choose([other],venus.Serial) is null,"Remembered phone absent must not fall back");
    Assert(UsbAutoPolicy.Choose([other],null) is null,"Unknown lone phone must need a manual connect");
    Assert(UsbAutoPolicy.Choose([other,venus],null)==venus);
    Assert(UsbAutoPolicy.Choose([venus,new UsbDevice("EFGH5678","Venus_E3")],null) is null,"Two default-model phones are ambiguous");
});
Check("USB auto: reverse list parsing",()=>{
    Assert(UsbAutoPolicy.HasReverse("UsbFfs tcp:47831 tcp:47831\n",47831));
    Assert(UsbAutoPolicy.HasReverse("(reverse) tcp:47831 tcp:47831\r\n",47831));
    Assert(!UsbAutoPolicy.HasReverse("UsbFfs tcp:47832 tcp:47832\n",47831));
    Assert(!UsbAutoPolicy.HasReverse("",47831));
});
Check("Default fits nonoverlapping grid",()=>WorkspaceRules.Validate(Sample()));
Check("Reject overlapping tiles",()=>{var d=Sample(); d.Profiles[0].Pages[0].Tiles[1].Column=0; Invalid(()=>WorkspaceRules.Validate(d));});
Check("Reject out of bounds resize",()=>{var d=Sample(); d.Profiles[0].Pages[0].Tiles[0].Width=7; Invalid(()=>WorkspaceRules.Validate(d));});
Check("IDs unique across profiles",()=>{var d=Sample(); var p=WorkspaceJson.Clone(d.Profiles[0]); p.Id="second"; d.Profiles.Add(p); Invalid(()=>WorkspaceRules.Validate(d));});
Check("No empty profile list",()=>{var d=Sample(); d.Profiles.Clear(); Invalid(()=>WorkspaceRules.Validate(d));});
Check("Label32 and control limits",()=>{var d=Sample(); d.Profiles[0].Pages[0].Tiles[0].Label=new string('a',33); Invalid(()=>WorkspaceRules.Validate(d));});
Check("Auto apps: valid names, unique per profile, max 8",()=>{
    var d=Sample();var page=d.Profiles[0].Pages[0];page.AutoApps=["code.exe","spotify.exe"];WorkspaceRules.Validate(d);
    var second=PageDefinition.CreateDefault();second.Tiles.Clear();second.AutoApps=["code.exe"];d.Profiles[0].Pages.Add(second);
    Invalid(()=>WorkspaceRules.Validate(d));second.AutoApps=["discord.exe"];WorkspaceRules.Validate(d);
    page.AutoApps=["C:\\Windows\\x.exe"];Invalid(()=>WorkspaceRules.Validate(d));
    page.AutoApps=["Code.exe"];Invalid(()=>WorkspaceRules.Validate(d));
    page.AutoApps=Enumerable.Range(0,9).Select(i=>$"a{i}.exe").ToList();Invalid(()=>WorkspaceRules.Validate(d));
    page.AutoApps=null!;Invalid(()=>WorkspaceRules.Validate(d));
});
Check("Auto apps: same app may open a page in each profile",()=>{
    var d=Sample();d.Profiles[0].Pages[0].AutoApps=["code.exe"];var p=WorkspaceJson.Clone(d.Profiles[0]);p.Id="p2";p.Pages[0].Id="pg2";
    foreach(var t in p.Pages[0].Tiles)t.Id=WorkspaceDocument.NewId();d.Profiles.Add(p);WorkspaceRules.Validate(d);
    var pages=AutoSwitchRules.PagesFor(d,"code.exe");Assert(pages.Length==2&&pages.Contains("pg2"));
    Assert(AutoSwitchRules.PagesFor(d,"notepad.exe").Length==0&&AutoSwitchRules.PagesFor(d,null).Length==0);
});
Check("Auto apps: normalize program names",()=>{
    Assert(AutoSwitchRules.Normalize(" Code.EXE ")=="code.exe");Assert(AutoSwitchRules.Normalize("spotify")=="spotify.exe");
    Assert(AutoSwitchRules.Normalize(@"C:\Apps\Discord.exe")=="discord.exe");Assert(AutoSwitchRules.Normalize("")is null);
    Assert(AutoSwitchRules.Normalize("bad|name.exe") is null);
});
Check("Foreground tracker ignores shell focus but keeps mapped Explorer",()=>{
    var t=new ForegroundTracker();var mapped=new HashSet<string>{"code.exe"};
    Assert(t.Observe("Code.exe",mapped)=="code.exe");
    Assert(t.Observe("explorer.exe",mapped)=="code.exe","Taskbar click must not change page");
    Assert(t.Observe("OmnexDeck.exe",mapped)=="code.exe");Assert(t.Observe(null,mapped)=="code.exe");
    Assert(t.Observe("notepad.exe",mapped)=="notepad.exe");
    mapped.Add("explorer.exe");Assert(t.Observe("explorer.exe",mapped)=="explorer.exe");
});
Check("Foreground tracker drops a closed app behind desktop focus",()=>{
    var t=new ForegroundTracker();var mapped=new HashSet<string>{"code.exe"};var open=true;
    t.Observe("code.exe",mapped,_=>open);
    Assert(t.Observe("explorer.exe",mapped,_=>open)=="code.exe","Still open: taskbar focus keeps page");
    open=false;Assert(t.Observe("explorer.exe",mapped,_=>open) is null,"Closed: desktop focus releases page");
    Assert(t.Observe(null,mapped,_=>false) is null);
});
Check("Phone save keeps host auto mapping and cannot add one",()=>{
    var baseline=Sample();baseline.Profiles[0].Pages[0].AutoApps=["code.exe"];
    var phone=WorkspaceJson.Clone(baseline);phone.Profiles[0].Pages[0].AutoApps=[];
    var added=PageDefinition.CreateDefault();added.Tiles.Clear();added.AutoApps=["cmd.exe"];phone.Profiles[0].Pages.Add(added);
    RemoteEditPolicy.KeepHostOnly(phone,baseline);
    Assert(phone.Profiles[0].Pages[0].AutoApps.SequenceEqual(["code.exe"]));Assert(added.AutoApps.Count==0);
    Assert(!ReferenceEquals(phone.Profiles[0].Pages[0].AutoApps,baseline.Profiles[0].Pages[0].AutoApps));
});
Check("Old documents without autoApps load with empty mapping",()=>{
    var node=System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(Sample(),WorkspaceJson.Options))!;
    foreach(var pg in node["profiles"]![0]!["pages"]!.AsArray()) pg!.AsObject().Remove("autoApps");
    var json=node.ToJsonString();
    Assert(!json.Contains("autoApps"),"fixture should omit autoApps");
    var d=JsonSerializer.Deserialize<WorkspaceDocument>(json,WorkspaceJson.Options)!;WorkspaceRules.Validate(d);
    Assert(d.Profiles[0].Pages[0].AutoApps.Count==0);
});
Check("Reject script URL",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="url",Target="javascript:alert(1)"})));
Check("HTTP website accepted",()=>WorkspaceRules.ValidateAction(new(){Kind="url",Target="https://example.com/path?q=a"}));
Check("Reject nested sequences",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="sequence",Steps=[new(){Kind="sequence",Steps=[new(){Kind="media",Target="playPause"}]}]})));
Check("Reject too long sequence",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="sequence",Steps=Enumerable.Range(0,7).Select(_=>new ActionDefinition{Kind="delay",DelayMs=5000}).ToList()})));
Check("Sequence bounded steps valid",()=>WorkspaceRules.ValidateAction(new(){Kind="sequence",Steps=[new(){Kind="hotkey",Target="CTRL+SHIFT+S"},new(){Kind="delay",DelayMs=500}]}));
Check("Unknown key rejected",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="hotkey",Target="CTRL+NOT_A_KEY"})));
Check("Modifier-only key rejected",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="hotkey",Target="CTRL+SHIFT"})));
Check("Duplicate modifier rejected",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="hotkey",Target="CTRL+CTRL+A"})));
Check("Standalone delay rejected",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="delay",DelayMs=100})));
Check("Null tile rejected as validation",()=>{var d=Sample();d.Profiles[0].Pages[0].Tiles.Add(null!);Invalid(()=>WorkspaceRules.Validate(d));});
Check("Incomplete sequence rejected before partial execution",()=>Invalid(()=>WorkspaceRules.ValidateAction(new(){Kind="sequence",Steps=[new(){Kind="media",Target="mute"},new(){Kind="none"}]})));
Check("Phone cannot introduce raw keystroke command",()=>{var baseline=Sample();var changed=WorkspaceJson.Clone(baseline);changed.Profiles[0].Pages[0].Tiles[0].Action=new(){Kind="hotkey",Target="WIN+R"};Invalid(()=>RemoteEditPolicy.Validate(changed,baseline));});
Check("Phone may relabel existing host hotkey",()=>{var baseline=Sample();baseline.Profiles[0].Pages[0].Tiles[0].Action=new(){Kind="hotkey",Target="CTRL+SHIFT+S"};var changed=WorkspaceJson.Clone(baseline);changed.Profiles[0].Pages[0].Tiles[0].Label="Kaydet";RemoteEditPolicy.Validate(changed,baseline);});
Check("Phone cannot introduce UNC folder",()=>{var baseline=Sample();var changed=WorkspaceJson.Clone(baseline);changed.Profiles[0].Pages[0].Tiles[0].Action=new(){Kind="folder",Target="\\\\server\\share"};Invalid(()=>RemoteEditPolicy.Validate(changed,baseline));});
var folder=Path.Combine(Path.GetTempPath(),"OmnexStudioTests-"+Guid.NewGuid()); Directory.CreateDirectory(folder);
try {
Check("New store empty revision zero",()=>{var s=new WorkspaceStore(folder); Assert(s.Read().Revision==0);});
Check("Commit advances revision and persists",()=>{var s=new WorkspaceStore(folder); var d=Sample(); var saved=s.Save(d,0); Assert(saved.Revision==1); Assert(new WorkspaceStore(folder).Read().Revision==1);});
Check("Stale save cannot clobber",()=>{var s=new WorkspaceStore(folder); var before=s.Read(); try{s.Save(Sample(),0); throw new Exception("No conflict");} catch(WorkspaceConflictException){} Assert(s.Read().Revision==before.Revision);});
Check("Read is a detached copy",()=>{var s=new WorkspaceStore(folder); var d=s.Read(); d.Profiles.Clear(); Assert(s.Read().Profiles.Count==1);});
Check("Invalid restore leaves stored data intact",()=>{var s=new WorkspaceStore(folder); var d=s.Read(); d.Profiles.Clear(); Invalid(()=>s.Save(d,d.Revision)); Assert(s.Read().Profiles.Count==1);});
Check("Legacy import once retains custom labels",()=>{var f=Path.Combine(folder,"migration"); var s=new WorkspaceStore(f); var imported=s.ImportLegacy("[{\"id\":\"old\",\"name\":\"Benim\",\"slots\":[{\"action\":\"app1\",\"label\":\"Özel\",\"icon\":\"code\",\"palette\":\"mint\"}]}]","old",new Dictionary<string,string>{{"app1",Path.Combine(folder,"demo.exe")}}); Assert(imported.Profiles[0].Name=="Benim"); Assert(imported.Profiles[0].Pages[0].Tiles[0].Label=="Özel"); Assert(imported.Profiles[0].Pages[0].Tiles[0].Action.Kind=="legacyApp"); try{s.ImportLegacy("[]","",new()); throw new Exception("Repeated migration accepted");}catch(WorkspaceConflictException){} });
Check("Concurrent compare-and-save has one winner",()=>{var s=new WorkspaceStore(Path.Combine(folder,"race")); int won=0,conflict=0; Parallel.For(0,8,_=>{try{s.Save(Sample(),0);Interlocked.Increment(ref won);}catch(WorkspaceConflictException){Interlocked.Increment(ref conflict);}}); Assert(won==1&&conflict==7);});
Check("Corrupt workspace opens recovery mode without overwrite",()=>{var f=Path.Combine(folder,"corrupt");Directory.CreateDirectory(f);File.WriteAllText(Path.Combine(f,"workspace.json"),"{oops");var s=new WorkspaceStore(f);Assert(s.RecoveryRequired);try{s.Save(Sample(),0);throw new Exception("Overwrote corrupt file");}catch(InvalidDataException){}Assert(File.ReadAllText(Path.Combine(f,"workspace.json"))=="{oops");});
Check("Latest history recovers corrupt primary ahead of rotating backup",()=>{var f=Path.Combine(folder,"recover");var s=new WorkspaceStore(f);s.Save(Sample(),0);s.Save(s.Read(),1);File.WriteAllText(Path.Combine(f,"workspace.json"),"{oops");var recovered=new WorkspaceStore(f);Assert(!recovered.RecoveryRequired&&recovered.Read().Revision==2&&recovered.RecoveryMessage!=null);Assert(Directory.GetFiles(f,"workspace.json.corrupt-*").Length==1);});
Check("Import notification runs outside store lock",()=>{var s=new WorkspaceStore(Path.Combine(folder,"notify"));bool blocked=false;s.Changed+=()=>{blocked=!Task.Run(()=>s.Read()).Wait(1000);};s.ImportLegacy("[]","",new());Assert(!blocked,"Notification held store lock");});
Check("Legacy invalid display text normalizes without data loss",()=>{var s=new WorkspaceStore(Path.Combine(folder,"normalize"));var d=s.ImportLegacy("[{\"id\":\"a\",\"name\":\"  \",\"slots\":[{\"action\":\"mute\",\"label\":\"\",\"icon\":\"mute\",\"palette\":\"coral\"}]}]","a",new());Assert(d.Profiles[0].Name=="Profil");Assert(d.Profiles[0].Pages[0].Tiles[0].Label=="Sessiz");});
Check("Missing primary restores latest committed layout rather than defaults",()=>{
    var f=Path.Combine(folder,"missing-primary");var s=new WorkspaceStore(f);var d=Sample();d.Profiles[0].Name="Benim düzenim";
    s.Save(d,0);d=s.Read();d.Profiles[0].Pages[0].Tiles[0].Label="Benim tarayıcım";s.Save(d,1);
    File.Delete(Path.Combine(f,"workspace.json"));var restored=new WorkspaceStore(f);
    Assert(restored.Read().Revision==2&&restored.Read().Profiles[0].Pages[0].Tiles[0].Label=="Benim tarayıcım");
    Assert(restored.RecoveryMessage!=null);
});
Check("History survives loss of both primary and rotating backup",()=>{
    var f=Path.Combine(folder,"history");var s=new WorkspaceStore(f);s.Save(Sample(),0);s.Save(s.Read(),1);
    File.Delete(Path.Combine(f,"workspace.json"));File.Delete(Path.Combine(f,"workspace.json.bak"));
    Assert(new WorkspaceStore(f).Read().Revision==2);
});
Check("Unreadable history blocks accidental default replacement",()=>{
    var f=Path.Combine(folder,"invalid-history");Directory.CreateDirectory(Path.Combine(f,"workspace-history"));
    File.WriteAllText(Path.Combine(f,"workspace-history","damaged.json"),"{bad");var s=new WorkspaceStore(f);
    Assert(s.RecoveryRequired);try{s.Save(Sample(),0);throw new Exception("History silently replaced");}catch(InvalidDataException){}
});
Check("Corrupt newest snapshot falls back to preceding valid snapshot",()=>{
    var f=Path.Combine(folder,"partial-history");var s=new WorkspaceStore(f);s.Save(Sample(),0);s.Save(s.Read(),1);
    File.Delete(Path.Combine(f,"workspace.json"));File.Delete(Path.Combine(f,"workspace.json.bak"));
    var latest=Directory.GetFiles(Path.Combine(f,"workspace-history"),"*.json").OrderDescending().First();File.WriteAllText(latest,"{bad");
    Assert(new WorkspaceStore(f).Read().Revision==1);
});
Check("USB memory round-trips and tolerates damage",()=>{
    var f=Path.Combine(folder,"usb");var m=new UsbMemory(f);Assert(m.Load() is null);
    m.Save("0123456789000001");Assert(new UsbMemory(f).Load()=="0123456789000001");
    File.WriteAllText(Path.Combine(f,"usb.json"),"{bad");Assert(m.Load() is null);
});
// ---------- Spotify (fake HTTP, never the real service) ----------
(SpotifyClient Client,FakeSpotify Http,SpotifyTokenStore Store) Spotify(string name,DateTimeOffset? expires=null) {
    var store=new SpotifyTokenStore(Path.Combine(folder,name),b=>b.Reverse().ToArray(),b=>b.Reverse().ToArray());
    store.SaveClientId("0123456789abcdef0123456789abcdef");
    store.Save(new("old-access","old-refresh",expires??DateTimeOffset.UtcNow.AddHours(1)));
    var http=new FakeSpotify(); return (new SpotifyClient(new HttpClient(http),store),http,store);
}
Check("Spotify PKCE challenge matches RFC 7636 vector",()=>Assert(SpotifyRules.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk")=="E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM"));
Check("Spotify URIs, client id and image hosts are validated",()=>{
    Assert(SpotifyRules.IsUri("spotify:track:4uLU6hMCjMI75M1A2tKUQC","track"));Assert(!SpotifyRules.IsUri("spotify:track:4uLU6hMCjMI75M1A2tKUQC","playlist"));
    Assert(!SpotifyRules.IsUri("spotify:track:../../me"));Assert(!SpotifyRules.IsUri("https://open.spotify.com/track/x"));
    Assert(SpotifyRules.IsClientId("0123456789abcdef0123456789abcdef"));Assert(!SpotifyRules.IsClientId("secret"));
    Assert(SpotifyRules.IsImageUrl("https://i.scdn.co/image/ab67"));Assert(!SpotifyRules.IsImageUrl("http://i.scdn.co/image/ab67"));Assert(!SpotifyRules.IsImageUrl("https://evil.example/i.scdn.co"));
    Assert(SpotifyRules.AuthorizeUrl("0123456789abcdef0123456789abcdef","ch","st").Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A47835%2Fcallback"));
});
Check("Spotify refresh rotates and persists the refresh token",()=>{
    var (c,h,st)=Spotify("rotate",DateTimeOffset.UtcNow.AddSeconds(-5));
    h.On("accounts.spotify.com/api/token",200,"{\"access_token\":\"new-access\",\"expires_in\":3600,\"refresh_token\":\"new-refresh\"}");
    h.On("/me/playlists",200,"{\"items\":[]}");
    c.Playlists().GetAwaiter().GetResult();
    Assert(st.Load()!.RefreshToken=="new-refresh"&&st.Load()!.AccessToken=="new-access");
    Assert(h.Bodies.Any(b=>b.Contains("grant_type=refresh_token")&&b.Contains("refresh_token=old-refresh")&&b.Contains("client_id=")));
    Assert(h.Auth.Last()=="Bearer new-access");
});
Check("Spotify refresh without new refresh token keeps the old one",()=>{
    var (c,h,st)=Spotify("keep",DateTimeOffset.UtcNow.AddSeconds(-5));
    h.On("accounts.spotify.com/api/token",200,"{\"access_token\":\"a2\",\"expires_in\":3600}");h.On("/me/playlists",200,"{\"items\":[]}");
    c.Playlists().GetAwaiter().GetResult();Assert(st.Load()!.RefreshToken=="old-refresh");
});
Check("Spotify 401 refreshes once and retries",()=>{
    var (c,h,_)=Spotify("retry");
    h.On("/me/playlists",401,"{}");h.On("/me/playlists",200,"{\"items\":[]}");
    h.On("accounts.spotify.com/api/token",200,"{\"access_token\":\"fresh\",\"expires_in\":3600}");
    c.Playlists().GetAwaiter().GetResult();Assert(h.Auth.SequenceEqual(["Bearer old-access","Bearer fresh"]));
});
Check("Spotify revoked session forgets tokens",()=>{
    var (c,h,st)=Spotify("revoked",DateTimeOffset.UtcNow.AddSeconds(-5));
    h.On("accounts.spotify.com/api/token",400,"{\"error\":\"invalid_grant\"}");
    try{c.Playlists().GetAwaiter().GetResult();throw new Exception("no error");}catch(SpotifyException e){Assert(e.Status==401);}
    Assert(st.Load() is null&&!c.Connected);
});
Check("Spotify 429 honours Retry-After without further requests",()=>{
    var (c,h,_)=Spotify("limit");h.On("/me/playlists",429,"{}",retryAfter:40);
    try{c.Playlists().GetAwaiter().GetResult();throw new Exception("no error");}catch(SpotifyException e){Assert(e.Status==429&&e.Message.Contains("40"));}
    var before=h.Requests;try{c.Recent().GetAwaiter().GetResult();}catch(SpotifyException e){Assert(e.Status==429);}
    Assert(h.Requests==before,"Blocked call must not reach Spotify");
});
Check("Spotify playlists and items parse the 2026 shape",()=>{
    var (c,h,_)=Spotify("parse");
    h.On("/me/playlists",200,"{\"items\":[{\"id\":\"37i9dQZF1DXcBWIGoYBM5M\",\"uri\":\"spotify:playlist:37i9dQZF1DXcBWIGoYBM5M\",\"name\":\"Odak\",\"items\":{\"total\":42},\"images\":[{\"url\":\"https://i.scdn.co/image/big\",\"width\":640},{\"url\":\"https://i.scdn.co/image/small\",\"width\":300}]},{\"id\":\"bad\",\"uri\":\"x\"}]}");
    var lists=c.Playlists().GetAwaiter().GetResult();Assert(lists.Length==1&&lists[0].Total==42&&lists[0].Image is not null);
    Assert(c.ImageUrl(lists[0].Image!)=="https://i.scdn.co/image/small","Smallest image at least 160 px");
    Assert(c.ImageUrl("0123456789abcdef0123456789abcdef") is null,"Unknown key resolves to nothing");
    h.On("/playlists/37i9dQZF1DXcBWIGoYBM5M/items",200,"{\"items\":[{\"is_local\":false,\"item\":{\"uri\":\"spotify:track:4uLU6hMCjMI75M1A2tKUQC\",\"name\":\"Şarkı\",\"duration_ms\":1000,\"artists\":[{\"name\":\"A\"},{\"name\":\"B\"}],\"album\":{\"name\":\"Al\"}}},{\"is_local\":true,\"item\":{\"uri\":\"spotify:local:x\",\"is_local\":true}},{\"item\":null},{\"track\":{\"uri\":\"spotify:track:7ouMYWpwJ422jRcDASZB7P\",\"name\":\"Eski\"}}]}");
    var tracks=c.PlaylistItems("37i9dQZF1DXcBWIGoYBM5M").GetAwaiter().GetResult();
    Assert(tracks.Length==2&&tracks[0].Artists=="A, B"&&tracks[0].Album=="Al"&&tracks[1].Name=="Eski");
    try{c.PlaylistItems("../me").GetAwaiter().GetResult();throw new Exception("accepted");}catch(SpotifyException e){Assert(e.Status==400);}
});
Check("Spotify null numbers (image width, progress) do not crash parsing",()=>{
    var (c,h,_)=Spotify("nulls");
    h.On("/me/playlists",200,"{\"items\":[{\"id\":\"37i9dQZF1DXcBWIGoYBM5M\",\"uri\":\"spotify:playlist:37i9dQZF1DXcBWIGoYBM5M\",\"name\":\"Mozaik\",\"items\":{\"total\":null},\"images\":[{\"url\":\"https://mosaic.scdn.co/640/x\",\"width\":null,\"height\":null}]}]}");
    var lists=c.Playlists().GetAwaiter().GetResult();Assert(lists.Length==1&&lists[0].Total==0&&lists[0].Image is not null);
    h.On("/me/player",200,"{\"is_playing\":false,\"progress_ms\":null,\"item\":null,\"device\":{\"name\":\"PC\"},\"shuffle_state\":false,\"repeat_state\":\"off\"}");
    var p=c.Player().GetAwaiter().GetResult();Assert(p.Available&&p.ProgressMs==0&&p.Title is null&&p.Device=="PC");
});
Check("Spotify playlists are read page by page",()=>{
    var (c,h,_)=Spotify("pages");
    string Page(int start,int count,bool more)=>"{\"next\":"+(more?"\"x\"":"null")+",\"items\":["+string.Join(",",Enumerable.Range(start,count).Select(i=>$"{{\"id\":\"{i:D22}\",\"uri\":\"spotify:playlist:{i:D22}\",\"name\":\"L{i}\"}}"))+"]}";
    h.On("offset=0",200,Page(0,50,true));h.On("offset=50",200,Page(50,12,false));
    var lists=c.Playlists().GetAwaiter().GetResult();Assert(lists.Length==62,$"got {lists.Length}");Assert(h.Requests==2);
    Assert(c.Playlists().GetAwaiter().GetResult().Length==62&&h.Requests==2,"Second read comes from cache");
});
Check("Spotify liked songs, like/unlike and once-per-track liked check",()=>{
    var (c,h,st)=Spotify("liked");
    st.Save(new("old-access","old-refresh",DateTimeOffset.UtcNow.AddHours(1),SpotifyRules.Scopes));
    Assert(c.ScopesComplete);
    h.On("/me/tracks",200,"{\"items\":[{\"added_at\":\"2026-01-01T00:00:00Z\",\"track\":{\"uri\":\"spotify:track:4uLU6hMCjMI75M1A2tKUQC\",\"name\":\"Sevdiğim\"}}]}");
    var liked=c.Liked().GetAwaiter().GetResult();Assert(liked.Length==1&&liked[0].Name=="Sevdiğim");
    var player="{\"is_playing\":true,\"progress_ms\":5,\"item\":{\"uri\":\"spotify:track:4uLU6hMCjMI75M1A2tKUQC\",\"name\":\"S\",\"duration_ms\":9}}";
    h.On("/me/player?",200,player);h.On("/me/player?",200,player);h.On("/me/library/contains",200,"[true]");
    Assert(c.Player().GetAwaiter().GetResult().Liked==true);
    Assert(c.Player().GetAwaiter().GetResult().Liked==true);
    Assert(h.Urls.Count(u=>u.Contains("/me/library/contains"))==1,"Liked state is checked once per track");
    h.On("/me/library?uris=",200,"");
    c.SetLiked("spotify:track:4uLU6hMCjMI75M1A2tKUQC",false).GetAwaiter().GetResult();
    Assert(h.Urls.Last().Contains("/me/library?uris=spotify%3Atrack%3A4uLU6hMCjMI75M1A2tKUQC"));
    try{c.SetLiked("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M",true).GetAwaiter().GetResult();throw new Exception("accepted");}catch(SpotifyException e){Assert(e.Status==400);}
});
Check("Spotify old sign-in without new scopes asks to reconnect",()=>{
    var (c,h,_)=Spotify("scopes");Assert(!c.ScopesComplete,"Token without scope info is incomplete");
    Assert(!SpotifyRules.HasAll("user-read-playback-state"));Assert(SpotifyRules.HasAll(SpotifyRules.Scopes));
    h.On("/me/tracks",403,"{\"error\":{\"status\":403,\"message\":\"Insufficient client scope\"}}");
    try{c.Liked().GetAwaiter().GetResult();throw new Exception("no error");}catch(SpotifyException e){Assert(e.Status==403&&e.Message.Contains("Yeniden bağlan"));}
});
Check("Spotify refresh keeps granted scope when omitted",()=>{
    var (c,h,st)=Spotify("scope-keep",DateTimeOffset.UtcNow.AddSeconds(-5));
    st.Save(new("a","r",DateTimeOffset.UtcNow.AddSeconds(-5),SpotifyRules.Scopes));
    h.On("accounts.spotify.com/api/token",200,"{\"access_token\":\"a2\",\"expires_in\":3600}");h.On("/me/top/tracks",200,"{\"items\":[]}");
    c.Top().GetAwaiter().GetResult();Assert(st.Load()!.Scope==SpotifyRules.Scopes);
});
Check("Spotify commands succeed when Spotify answers 200 with a plain-text body",()=>{
    var (c,h,_)=Spotify("plain");
    foreach(var cmd in new[]{"next","previous","pause","resume"}) h.On("/me/player/"+(cmd=="resume"?"play":cmd),200,"TxVmEGWxYz");
    h.On("/me/player/shuffle",200,"Bk4p");h.On("/me/player/repeat",200,"vA9");h.On("/me/player/seek",200,"e");h.On("/me/library?uris=",200,"C");
    c.Control("next",null).GetAwaiter().GetResult();c.Control("previous",null).GetAwaiter().GetResult();c.Control("pause",null).GetAwaiter().GetResult();
    c.Control("shuffle","true").GetAwaiter().GetResult();c.Control("repeat","context").GetAwaiter().GetResult();c.Control("seek","1000").GetAwaiter().GetResult();
    c.SetLiked("spotify:track:4uLU6hMCjMI75M1A2tKUQC",true).GetAwaiter().GetResult();
    h.On("/me/player/devices",200,"{\"devices\":[{\"id\":\"pc1\",\"type\":\"Computer\"}]}");h.On("/me/player/play",200,"F");
    c.Play(null,"spotify:track:4uLU6hMCjMI75M1A2tKUQC").GetAwaiter().GetResult();
    h.On("/me/top/tracks",200,"not json");Assert(c.Top().GetAwaiter().GetResult().Length==0,"Non-JSON data answer is empty, not a crash");
});
Check("Spotify search, queue and add-to-queue",()=>{
    var (c,h,_)=Spotify("search");
    h.On("/search?",200,"{\"tracks\":{\"items\":[{\"uri\":\"spotify:track:4uLU6hMCjMI75M1A2tKUQC\",\"name\":\"Kam\",\"artists\":[{\"name\":\"Pentagram\"}],\"album\":{\"images\":[{\"url\":\"https://i.scdn.co/image/a\",\"width\":300}]}}]},\"artists\":{\"items\":[{\"uri\":\"spotify:artist:0OdUWJ0sBjDrqHygGUXeCF\",\"name\":\"Pentagram\",\"images\":[]}]},\"albums\":{\"items\":[{\"uri\":\"spotify:album:2up3OPMp9Tb4dAKM2erWXQ\",\"name\":\"Anatolia\",\"artists\":[{\"name\":\"Pentagram\"}]},{\"uri\":\"bad\"}]}}");
    var r=c.Search("  pentagram ").GetAwaiter().GetResult();
    Assert(r.Length==3&&r[0].Kind=="track"&&r[0].Image is not null&&r[1].Kind=="artist"&&r[2].Detail=="Albüm · Pentagram");
    Assert(h.Urls.Last().Contains("q=pentagram")&&h.Urls.Last().Contains("type=track,album,artist"));
    try{c.Search("").GetAwaiter().GetResult();throw new Exception("accepted");}catch(SpotifyException e){Assert(e.Status==400);}
    h.On("/me/player/queue",200,"{\"currently_playing\":null,\"queue\":[{\"uri\":\"spotify:track:7ouMYWpwJ422jRcDASZB7P\",\"name\":\"Sonra\"},{\"uri\":\"spotify:episode:x\",\"type\":\"episode\"}]}");
    Assert(c.Queue().GetAwaiter().GetResult().Single().Name=="Sonra");
    var (c2,h2,_)=Spotify("queue-add");h2.On("/me/player/queue?uri=",200,"Q1");
    c2.AddToQueue("spotify:track:4uLU6hMCjMI75M1A2tKUQC").GetAwaiter().GetResult();
    Assert(h2.Urls.Last().Contains("queue?uri=spotify%3Atrack%3A4uLU6hMCjMI75M1A2tKUQC"));
    try{c2.AddToQueue("spotify:album:2up3OPMp9Tb4dAKM2erWXQ").GetAwaiter().GetResult();throw new Exception("accepted");}catch(SpotifyException e){Assert(e.Status==400);}
});
Check("GPU temperature is the core, never hot spot or memory junction",()=>{
    Assert(PrimaryTemperature.Select("Gpu",[("GPU Core",42f),("GPU Hot Spot",50.4f),("GPU Memory Junction",46f)])==42f);
    Assert(PrimaryTemperature.Select("Gpu",[("GPU Hot Spot",50.4f),("GPU Memory Junction",46f)]) is null,"No core sensor means unreadable");
    Assert(PrimaryTemperature.Select("Gpu",[("GPU Core",0f),("GPU Hot Spot",50f)]) is null);
    Assert(PrimaryTemperature.Select("Gpu",[("GPU Core",42f),("GPU Core",61f)])==61f);
    Assert(PrimaryTemperature.Select("Cpu",[("CCD1 (Tdie)",71.25f),("Core (Tctl/Tdie)",74.25f)])==74.25f);
    Assert(PrimaryTemperature.Select("Cpu",[("Thermal Sensor High Limit",85f)]) is null);
});
Check("Spotify play targets this PC and reports a missing device honestly",()=>{
    var (c,h,_)=Spotify("play");
    h.On("/me/player/devices",200,"{\"devices\":[{\"id\":\"phone1\",\"type\":\"Smartphone\",\"is_active\":false},{\"id\":\"pc1\",\"type\":\"Computer\",\"is_active\":false}]}");
    h.On("/me/player/play",204,"");
    c.Play("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M","spotify:track:4uLU6hMCjMI75M1A2tKUQC").GetAwaiter().GetResult();
    Assert(h.Urls.Last().Contains("device_id=pc1"));Assert(h.Bodies.Last().Contains("\"context_uri\":\"spotify:playlist:37i9dQZF1DXcBWIGoYBM5M\"")&&h.Bodies.Last().Contains("\"offset\":{\"uri\":\"spotify:track:4uLU6hMCjMI75M1A2tKUQC\"}"));
    var (c2,h2,_)=Spotify("play-none");h2.On("/me/player/devices",200,"{\"devices\":[]}");
    try{c2.Play(null,"spotify:track:4uLU6hMCjMI75M1A2tKUQC").GetAwaiter().GetResult();throw new Exception("fake success");}catch(SpotifyException e){Assert(e.Status==404&&e.Message.Contains("Spotify açık değil"));}
    try{c.Control("rm -rf",null).GetAwaiter().GetResult();throw new Exception("accepted");}catch(SpotifyException e){Assert(e.Status==400);}
});
} finally { Directory.Delete(folder,true); }
Console.WriteLine($"{passed} studio checks passed");




sealed class FakeSpotify : HttpMessageHandler
{
    private readonly List<(string Path,int Status,string Body,int? RetryAfter)> queue=[];
    public readonly List<string> Bodies=[], Auth=[], Urls=[];
    public int Requests;
    public void On(string path,int status,string body,int? retryAfter=null)=>queue.Add((path,status,body,retryAfter));
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken) {
        Requests++; var url=request.RequestUri!.ToString(); Urls.Add(url);
        if(request.Content is not null) Bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
        if(request.Headers.Authorization is { } a) Auth.Add(a.ToString());
        var i=queue.FindIndex(x=>url.Contains(x.Path)); if(i<0) throw new Exception("Unexpected request "+url);
        var r=queue[i]; if(queue.Count(x=>x.Path==r.Path)>1) queue.RemoveAt(i);
        var response=new HttpResponseMessage((System.Net.HttpStatusCode)r.Status){Content=new StringContent(r.Body)};
        if(r.RetryAfter is {} s) response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(s));
        return response;
    }
}
