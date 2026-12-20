using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Omnex.Host;

/// <summary>Fixed values and validation for the Spotify Web API link. The phone only ever sends ids/URIs checked here.</summary>
public static partial class SpotifyRules
{
    public const int CallbackPort=47835;
    public const string RedirectUri="http://127.0.0.1:47835/callback";
    public const string Scopes="user-read-playback-state user-modify-playback-state user-read-currently-playing user-read-recently-played playlist-read-private playlist-read-collaborative user-library-read user-library-modify user-top-read";
    /// <summary>Scopes added in 0.7 (liked songs, top tracks). A sign-in without them must reconnect once.</summary>
    public static readonly string[] Required=Scopes.Split(' ');
    public static bool HasAll(string? granted)=>granted is not null&&Required.All(s=>granted.Split(' ').Contains(s));
    [GeneratedRegex("^spotify:(track|playlist|album|artist):[A-Za-z0-9]{22}$")] private static partial Regex UriPattern();
    [GeneratedRegex("^[A-Za-z0-9]{22}$")] private static partial Regex IdPattern();
    [GeneratedRegex("^[0-9a-fA-F]{32}$")] private static partial Regex ClientPattern();
    [GeneratedRegex("^[0-9a-f]{32}$")] private static partial Regex KeyPattern();
    public static bool IsUri(string? value,params string[] kinds)=>value is not null&&UriPattern().IsMatch(value)&&(kinds.Length==0||kinds.Contains(value.Split(':')[1]));
    public static bool IsId(string? value)=>value is not null&&IdPattern().IsMatch(value);
    public static bool IsClientId(string? value)=>value is not null&&ClientPattern().IsMatch(value);
    public static bool IsImageKey(string? value)=>value is not null&&KeyPattern().IsMatch(value);
    /// <summary>Cover art is fetched only from Spotify's image CDNs, never from an address the phone supplies.</summary>
    public static bool IsImageUrl(string? url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)&&u.Scheme=="https"&&
        (u.Host.EndsWith(".scdn.co",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".spotifycdn.com",StringComparison.OrdinalIgnoreCase));
    public static (string Verifier,string Challenge) Pkce() {
        var verifier=Base64Url(RandomNumberGenerator.GetBytes(48));
        return (verifier,Challenge(verifier));
    }
    public static string Challenge(string verifier)=>Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    public static string NewState()=>Base64Url(RandomNumberGenerator.GetBytes(24));
    public static string AuthorizeUrl(string clientId,string challenge,string state)=>
        "https://accounts.spotify.com/authorize?response_type=code&client_id="+Uri.EscapeDataString(clientId)+"&scope="+Uri.EscapeDataString(Scopes)+
        "&redirect_uri="+Uri.EscapeDataString(RedirectUri)+"&code_challenge_method=S256&code_challenge="+challenge+"&state="+Uri.EscapeDataString(state);
    private static string Base64Url(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
}

public sealed record SpotifyTokens(string AccessToken,string RefreshToken,DateTimeOffset ExpiresAt,string? Scope=null);

/// <summary>Client id (not secret) in spotify.json; tokens DPAPI-protected in spotify.bin. Neither is part of deck backups.</summary>
public sealed class SpotifyTokenStore(string folder,Func<byte[],byte[]> protect,Func<byte[],byte[]> unprotect)
{
    private readonly object sync=new();
    private string TokenFile => Path.Combine(folder,"spotify.bin");
    private string ConfigFile => Path.Combine(folder,"spotify.json");
    private sealed record Config(string ClientId);
    private sealed record Stored(string AccessToken,string RefreshToken,long ExpiresAt,string? Scope=null);
    public string? ClientId { get { lock(sync) {
        try { return File.Exists(ConfigFile)&&JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))?.ClientId is { } id&&SpotifyRules.IsClientId(id)?id:null; }
        catch(Exception ex) when(ex is IOException or JsonException) { return null; } } } }
    public void SaveClientId(string clientId) { lock(sync) Write(ConfigFile,Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Config(clientId)))); }
    public SpotifyTokens? Load() { lock(sync) {
        try {
            if(!File.Exists(TokenFile)) return null;
            var s=JsonSerializer.Deserialize<Stored>(unprotect(File.ReadAllBytes(TokenFile)));
            return s is null||s.RefreshToken.Length==0?null:new(s.AccessToken,s.RefreshToken,DateTimeOffset.FromUnixTimeSeconds(s.ExpiresAt),s.Scope);
        } catch(Exception ex) when(ex is IOException or JsonException or CryptographicException) { return null; } } }
    public void Save(SpotifyTokens tokens) { lock(sync) Write(TokenFile,protect(JsonSerializer.SerializeToUtf8Bytes(new Stored(tokens.AccessToken,tokens.RefreshToken,tokens.ExpiresAt.ToUnixTimeSeconds(),tokens.Scope)))); }
    public void Forget() { lock(sync) if(File.Exists(TokenFile)) File.Delete(TokenFile); }
    private void Write(string file,byte[] bytes) { Directory.CreateDirectory(folder); var tmp=file+".tmp"; File.WriteAllBytes(tmp,bytes); File.Move(tmp,file,true); }
}

public sealed class SpotifyException(string message,int status=0) : Exception(message) { public int Status { get; }=status; }

public sealed record SpotifyPlaylist(string Id,string Uri,string Name,int Total,string? Image);
public sealed record SpotifyTrack(string Uri,string Name,string Artists,string Album,int DurationMs,string? Image);
/// <summary>One search hit. Kind is track, album or artist; albums and artists are played as a context.</summary>
public sealed record SpotifyResult(string Uri,string Kind,string Name,string Detail,string? Image);
public sealed record SpotifyPlayer(bool Available,bool IsPlaying,string? Title,string? Artists,string? Image,int ProgressMs,int DurationMs,bool Shuffle,string Repeat,string? Device,string? ContextUri,string? TrackUri,bool? Liked=null);

/// <summary>Spotify Web API on demand only (never from the 2 s status loop): playlists are cached, 429 Retry-After is honoured.</summary>
public sealed class SpotifyClient(HttpClient http,SpotifyTokenStore store,Func<DateTimeOffset>? clock=null)
{
    private const string Api="https://api.spotify.com/v1";
    private readonly Func<DateTimeOffset> now=clock??(()=>DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim refresh=new(1,1);
    private readonly ConcurrentDictionary<string,string> images=new();
    private DateTimeOffset blockedUntil;
    private (DateTimeOffset At,SpotifyPlaylist[] Items)? playlistCache;
    public SpotifyTokenStore Store => store;
    public bool Connected => store.Load() is not null;
    /// <summary>False when the stored sign-in predates the liked/top scopes (or Spotify did not report scopes).</summary>
    public bool ScopesComplete => store.Load() is { } t&&SpotifyRules.HasAll(t.Scope);
    private (string Uri,bool Liked)? likedCache;

    // ---------- auth ----------
    public async Task Exchange(string clientId,string code,string verifier,CancellationToken token=default) {
        var tokens=await TokenRequest(new() { ["grant_type"]="authorization_code",["code"]=code,["redirect_uri"]=SpotifyRules.RedirectUri,["client_id"]=clientId,["code_verifier"]=verifier },null,token)
            ??throw new SpotifyException("Spotify giriş yanıtında yenileme anahtarı yok.");
        store.SaveClientId(clientId); store.Save(tokens); playlistCache=null;
    }
    public void Disconnect() { store.Forget(); playlistCache=null; likedCache=null; images.Clear(); }
    private async Task<string> AccessToken(bool force,CancellationToken token) {
        var current=store.Load()??throw new SpotifyException("Spotify bağlı değil. Windows Studio'da Ses ve medya bölümünden bağlanın.",401);
        if(!force&&now()<current.ExpiresAt.AddSeconds(-60)) return current.AccessToken;
        await refresh.WaitAsync(token);
        try {
            var latest=store.Load()??throw new SpotifyException("Spotify bağlı değil.",401);
            if(latest.AccessToken!=current.AccessToken&&now()<latest.ExpiresAt.AddSeconds(-60)) return latest.AccessToken; // refreshed by another caller
            var clientId=store.ClientId??throw new SpotifyException("Spotify istemci kimliği eksik; yeniden bağlanın.",401);
            var renewed=await TokenRequest(new() { ["grant_type"]="refresh_token",["refresh_token"]=latest.RefreshToken,["client_id"]=clientId },latest.RefreshToken,token);
            store.Save(renewed! with { Scope=renewed.Scope??latest.Scope }); return renewed!.AccessToken;
        } finally { refresh.Release(); }
    }
    /// <summary>Refresh may rotate the refresh token; when the response omits it the previous one stays valid.</summary>
    private async Task<SpotifyTokens?> TokenRequest(Dictionary<string,string> form,string? previousRefresh,CancellationToken token) {
        using var response=await http.PostAsync("https://accounts.spotify.com/api/token",new FormUrlEncodedContent(form),token);
        var text=await response.Content.ReadAsStringAsync(token);
        if(!response.IsSuccessStatusCode) {
            if(text.Contains("invalid_grant",StringComparison.Ordinal)) { store.Forget(); throw new SpotifyException("Spotify oturumu geçersiz veya süresi doldu; Windows Studio'dan yeniden bağlanın.",401); }
            if(text.Contains("invalid_client",StringComparison.Ordinal)) throw new SpotifyException("Spotify istemci kimliği kabul edilmedi. Developer Dashboard'daki Client ID'yi ve Redirect URI'yi kontrol edin.",400);
            throw new SpotifyException($"Spotify girişi başarısız ({(int)response.StatusCode}).",(int)response.StatusCode);
        }
        using var doc=JsonDocument.Parse(text); var r=doc.RootElement;
        var access=r.GetProperty("access_token").GetString()??throw new SpotifyException("Spotify erişim anahtarı vermedi.");
        var refreshToken=r.TryGetProperty("refresh_token",out var rt)&&rt.GetString() is { Length:>0 } fresh?fresh:previousRefresh;
        if(refreshToken is null) return null;
        var seconds=r.TryGetProperty("expires_in",out var e)&&e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out var s)?Math.Clamp(s,60,86400):3600;
        var scope=r.TryGetProperty("scope",out var sc)&&sc.ValueKind==JsonValueKind.String?sc.GetString():null;
        return new(access,refreshToken,now().AddSeconds(seconds),scope);
    }

    // ---------- requests ----------
    /// <param name="readBody">False for commands: Spotify answers them with 200/204 and sometimes a plain-text body
    /// (not JSON); success is the status code alone, the body is never parsed.</param>
    private async Task<JsonDocument?> Send(HttpMethod method,string path,object? body=null,CancellationToken token=default,bool readBody=true) {
        if(now()<blockedUntil) throw new SpotifyException($"Spotify istek sınırı doldu; {Math.Ceiling((blockedUntil-now()).TotalSeconds)} sn sonra yeniden deneyin.",429);
        for(int attempt=0;;attempt++) {
            using var request=new HttpRequestMessage(method,Api+path);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await AccessToken(attempt>0,token));
            if(body is not null) request.Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json");
            using var response=await http.SendAsync(request,token);
            if(response.StatusCode==HttpStatusCode.Unauthorized&&attempt==0) continue; // expired early: refresh once
            if(response.StatusCode==HttpStatusCode.TooManyRequests) {
                var wait=response.Headers.RetryAfter?.Delta??TimeSpan.FromSeconds(30); blockedUntil=now()+wait;
                throw new SpotifyException($"Spotify istek sınırı doldu; {Math.Ceiling(wait.TotalSeconds)} sn sonra yeniden deneyin.",429);
            }
            if(response.StatusCode==HttpStatusCode.NoContent) return null;
            var text=await response.Content.ReadAsStringAsync(token);
            if(!response.IsSuccessStatusCode) throw Failure(response.StatusCode,text);
            if(!readBody) return null;
            var trimmed=text.TrimStart();
            return trimmed.Length==0||trimmed[0] is not ('{' or '[')?null:JsonDocument.Parse(text);
        }
    }
    private static SpotifyException Failure(HttpStatusCode status,string text) {
        string? reason=null; try { using var d=JsonDocument.Parse(text); if(d.RootElement.TryGetProperty("error",out var e)&&e.ValueKind==JsonValueKind.Object&&e.TryGetProperty("reason",out var r)) reason=r.GetString(); } catch(JsonException) { }
        return status switch {
            HttpStatusCode.NotFound when reason=="NO_ACTIVE_DEVICE" => new("Spotify'da etkin cihaz yok. Bilgisayarda Spotify'ı açın.",404),
            HttpStatusCode.Forbidden when reason=="PREMIUM_REQUIRED" => new("Bu işlem Spotify Premium gerektiriyor.",403),
            HttpStatusCode.Forbidden when text.Contains("scope",StringComparison.OrdinalIgnoreCase) => new("Bu bölüm yeni bir izin istiyor: Windows Studio › Ses ve medya › Spotify › Yeniden bağlan.",403),
            HttpStatusCode.Forbidden => new("Spotify bu işlemi reddetti. Hesabın Premium olduğunu ve uygulamanın Developer Dashboard'da kullanıcı listesinde olduğunu kontrol edin.",403),
            HttpStatusCode.NotFound => new("Spotify içeriği bulunamadı veya erişilemiyor.",404),
            _ => new($"Spotify isteği başarısız ({(int)status}).",(int)status)
        };
    }

    // ---------- data ----------
    public async Task<SpotifyPlaylist[]> Playlists(bool refreshCache=false,CancellationToken token=default) {
        if(!refreshCache&&playlistCache is { } c&&now()-c.At<TimeSpan.FromMinutes(2)) return c.Items;
        // Spotify returns at most 50 per page; read up to 4 pages (200 lists) on demand, then cache.
        var all=new List<JsonElement>(); var docs=new List<JsonDocument>();
        try {
            for(int offset=0;offset<200;offset+=50) {
                var page=await Send(HttpMethod.Get,$"/me/playlists?limit=50&offset={offset}",token:token); if(page is null) break;
                docs.Add(page); var got=Items(page).ToArray(); all.AddRange(got);
                if(got.Length<50||!(page.RootElement.TryGetProperty("next",out var next)&&next.ValueKind==JsonValueKind.String)) break;
            }
            var items=Parse(all); playlistCache=(now(),items); return items;
        } finally { foreach(var d in docs) d.Dispose(); }
    }
    private SpotifyPlaylist[] Parse(IEnumerable<JsonElement> list) {
        var items=list.Select(p=> {
            var id=Str(p,"id"); var uri=Str(p,"uri"); if(!SpotifyRules.IsId(id)||!SpotifyRules.IsUri(uri,"playlist")) return null;
            int total=Total(p,"items")??Total(p,"tracks")??0;
            return new SpotifyPlaylist(id!,uri!,Clip(Str(p,"name"),80)??"Çalma listesi",total,Image(p,160));
        }).OfType<SpotifyPlaylist>().DistinctBy(p=>p.Id).ToArray();
        return items;
    }
    public async Task<SpotifyTrack[]> PlaylistItems(string id,CancellationToken token=default) {
        if(!SpotifyRules.IsId(id)) throw new SpotifyException("Geçersiz çalma listesi.",400);
        using var doc=await Send(HttpMethod.Get,$"/playlists/{id}/items?limit=100&additional_types=track",token:token);
        return Items(doc).Select(e=>Track(e.TryGetProperty("item",out var i)&&i.ValueKind==JsonValueKind.Object?i:e.TryGetProperty("track",out var t)?t:default)).OfType<SpotifyTrack>().ToArray();
    }
    public async Task<SpotifyTrack[]> Recent(CancellationToken token=default) {
        using var doc=await Send(HttpMethod.Get,"/me/player/recently-played?limit=50",token:token);
        return Items(doc).Select(e=>Track(e.TryGetProperty("track",out var t)?t:default)).OfType<SpotifyTrack>().DistinctBy(t=>t.Uri).Take(30).ToArray();
    }
    /// <summary>Liked songs (GET /me/tracks, items[].track), up to 150 in three pages.</summary>
    public async Task<SpotifyTrack[]> Liked(CancellationToken token=default) {
        var tracks=new List<SpotifyTrack>();
        for(int offset=0;offset<150;offset+=50) {
            using var page=await Send(HttpMethod.Get,$"/me/tracks?limit=50&offset={offset}",token:token); if(page is null) break;
            var got=Items(page).ToArray(); tracks.AddRange(got.Select(e=>Track(e.TryGetProperty("track",out var t)?t:default)).OfType<SpotifyTrack>());
            if(got.Length<50) break;
        }
        return tracks.ToArray();
    }
    public async Task<SpotifyTrack[]> Top(CancellationToken token=default) {
        using var doc=await Send(HttpMethod.Get,"/me/top/tracks?limit=50&time_range=short_term",token:token);
        return Items(doc).Select(Track).OfType<SpotifyTrack>().ToArray();
    }
    /// <summary>Saves or removes a track via the 2026 /me/library endpoint (uris query).</summary>
    public async Task SetLiked(string trackUri,bool liked,CancellationToken token=default) {
        if(!SpotifyRules.IsUri(trackUri,"track")) throw new SpotifyException("Geçersiz şarkı.",400);
        using var _=await Send(liked?HttpMethod.Put:HttpMethod.Delete,"/me/library?uris="+Uri.EscapeDataString(trackUri),token:token,readBody:false);
        likedCache=(trackUri,liked);
    }
    /// <summary>Checked once per track change, never on every 4 s poll.</summary>
    private async Task<bool?> IsLiked(string trackUri,CancellationToken token) {
        if(likedCache is { } c&&c.Uri==trackUri) return c.Liked;
        if(!ScopesComplete) return null;
        try {
            using var doc=await Send(HttpMethod.Get,"/me/library/contains?uris="+Uri.EscapeDataString(trackUri),token:token);
            if(doc?.RootElement is { ValueKind:JsonValueKind.Array } a&&a.GetArrayLength()==1&&a[0].ValueKind is JsonValueKind.True or JsonValueKind.False) {
                var liked=a[0].ValueKind==JsonValueKind.True; likedCache=(trackUri,liked); return liked;
            }
        } catch(SpotifyException ex) when(ex.Status is 403 or 404) { }
        return null;
    }
    /// <summary>Tracks first (10), then up to 3 artists and 5 albums. Spotify caps search at 10 per type.</summary>
    public async Task<SpotifyResult[]> Search(string query,CancellationToken token=default) {
        var q=query.Trim();
        if(q.Length is <1 or >100||q.Any(char.IsControl)) throw new SpotifyException("Arama 1–100 karakter olmalı.",400);
        using var doc=await Send(HttpMethod.Get,"/search?type=track,album,artist&limit=10&q="+Uri.EscapeDataString(q),token:token);
        if(doc is null) return [];
        IEnumerable<JsonElement> Of(string kind)=>doc.RootElement.TryGetProperty(kind,out var o)&&o.ValueKind==JsonValueKind.Object&&o.TryGetProperty("items",out var i)&&i.ValueKind==JsonValueKind.Array?i.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.Object).ToArray():[];
        string Artists(JsonElement e)=>e.TryGetProperty("artists",out var a)&&a.ValueKind==JsonValueKind.Array?string.Join(", ",a.EnumerateArray().Select(x=>Str(x,"name")).OfType<string>()):"";
        var results=new List<SpotifyResult>();
        foreach(var t in Of("tracks")) if(Track(t) is { } track) results.Add(new(track.Uri,"track",track.Name,track.Artists,track.Image));
        foreach(var a in Of("artists").Take(3)) if(Str(a,"uri") is { } u&&SpotifyRules.IsUri(u,"artist")) results.Add(new(u,"artist",Clip(Str(a,"name"),120)??"Sanatçı","Sanatçı",Image(a,160)));
        foreach(var a in Of("albums").Take(5)) if(Str(a,"uri") is { } u&&SpotifyRules.IsUri(u,"album")) results.Add(new(u,"album",Clip(Str(a,"name"),120)??"Albüm","Albüm · "+(Clip(Artists(a),100)??""),Image(a,160)));
        return results.ToArray();
    }
    /// <summary>What plays next (GET /me/player/queue). Episodes and local files are skipped; at most 20.</summary>
    public async Task<SpotifyTrack[]> Queue(CancellationToken token=default) {
        using var doc=await Send(HttpMethod.Get,"/me/player/queue",token:token);
        if(doc?.RootElement.TryGetProperty("queue",out var q)!=true||q.ValueKind!=JsonValueKind.Array) return [];
        return q.EnumerateArray().Select(Track).OfType<SpotifyTrack>().Take(20).ToArray();
    }
    public async Task AddToQueue(string trackUri,CancellationToken token=default) {
        if(!SpotifyRules.IsUri(trackUri,"track")) throw new SpotifyException("Geçersiz şarkı.",400);
        using var _=await Send(HttpMethod.Post,"/me/player/queue?uri="+Uri.EscapeDataString(trackUri),token:token,readBody:false);
    }
    public async Task<SpotifyPlayer> Player(CancellationToken token=default) {
        using var doc=await Send(HttpMethod.Get,"/me/player?additional_types=track",token:token);
        if(doc is null) return new(false,false,null,null,null,0,0,false,"off",null,null,null);
        var r=doc.RootElement; var item=r.TryGetProperty("item",out var i)&&i.ValueKind==JsonValueKind.Object?Track(i):null;
        string? device=r.TryGetProperty("device",out var d)&&d.ValueKind==JsonValueKind.Object?Clip(Str(d,"name"),60):null;
        string? context=r.TryGetProperty("context",out var c)&&c.ValueKind==JsonValueKind.Object&&Str(c,"uri") is { } cu&&SpotifyRules.IsUri(cu)?cu:null;
        bool? liked=item is null?null:await IsLiked(item.Uri,token);
        return new(true,r.TryGetProperty("is_playing",out var p)&&p.ValueKind==JsonValueKind.True,item?.Name,item?.Artists,
            item is null?null:Image(i,640),Int(r,"progress_ms"),item?.DurationMs??0,r.TryGetProperty("shuffle_state",out var s)&&s.ValueKind==JsonValueKind.True,
            Str(r,"repeat_state") is "track" or "context" ? Str(r,"repeat_state")! : "off",device,context,item?.Uri,liked);
    }
    /// <summary>Plays a track (optionally inside its playlist/album) or a whole playlist on this PC's Spotify or the active device.</summary>
    public async Task Play(string? contextUri,string? trackUri,CancellationToken token=default) {
        if(contextUri is not null&&!SpotifyRules.IsUri(contextUri,"playlist","album","artist")) throw new SpotifyException("Geçersiz çalma listesi.",400);
        if(trackUri is not null&&!SpotifyRules.IsUri(trackUri,"track")) throw new SpotifyException("Geçersiz şarkı.",400);
        if(contextUri is null&&trackUri is null) throw new SpotifyException("Çalınacak içerik seçilmedi.",400);
        var device=await TargetDevice(token);
        object body=contextUri is null?new { uris=new[]{trackUri} }:trackUri is null||contextUri.StartsWith("spotify:artist:",StringComparison.Ordinal)?new { context_uri=contextUri }:new { context_uri=contextUri,offset=new { uri=trackUri } };
        using var _=await Send(HttpMethod.Put,"/me/player/play?device_id="+Uri.EscapeDataString(device),body,token,readBody:false);
    }
    private async Task<string> TargetDevice(CancellationToken token) {
        using var doc=await Send(HttpMethod.Get,"/me/player/devices",token:token);
        var devices=doc?.RootElement.TryGetProperty("devices",out var list)==true&&list.ValueKind==JsonValueKind.Array?list.EnumerateArray().ToArray():[];
        bool Usable(JsonElement d)=>Str(d,"id") is { Length:>0 }&&!(d.TryGetProperty("is_restricted",out var r)&&r.ValueKind==JsonValueKind.True);
        var pick=devices.Where(Usable).OrderByDescending(d=>d.TryGetProperty("is_active",out var a)&&a.ValueKind==JsonValueKind.True)
            .ThenByDescending(d=>string.Equals(Str(d,"type"),"Computer",StringComparison.OrdinalIgnoreCase)).Select(d=>Str(d,"id")).FirstOrDefault();
        return pick??throw new SpotifyException("Spotify açık değil. Bilgisayarda Spotify uygulamasını açıp tekrar deneyin.",404);
    }
    public async Task Control(string command,string? value,CancellationToken token=default) {
        (HttpMethod Method,string Path) call=command switch {
            "next" => (HttpMethod.Post,"/me/player/next"),
            "previous" => (HttpMethod.Post,"/me/player/previous"),
            "pause" => (HttpMethod.Put,"/me/player/pause"),
            "resume" => (HttpMethod.Put,"/me/player/play"),
            "shuffle" when value is "true" or "false" => (HttpMethod.Put,"/me/player/shuffle?state="+value),
            "repeat" when value is "off" or "context" or "track" => (HttpMethod.Put,"/me/player/repeat?state="+value),
            "seek" when int.TryParse(value,out var ms)&&ms is >=0 and <=86_400_000 => (HttpMethod.Put,"/me/player/seek?position_ms="+ms),
            _ => throw new SpotifyException("Desteklenmeyen Spotify komutu.",400)
        };
        using var _=await Send(call.Method,call.Path,token:token,readBody:false);
    }

    // ---------- images ----------
    /// <summary>Resolves an opaque key the host itself handed out; the phone can never make the host fetch an arbitrary URL.</summary>
    public string? ImageUrl(string key)=>SpotifyRules.IsImageKey(key)&&images.TryGetValue(key,out var url)?url:null;
    public async Task<byte[]?> ImageBytes(string key,string cacheFolder,CancellationToken token=default) {
        if(ImageUrl(key) is not { } url) return null;
        var file=Path.Combine(cacheFolder,key+".img");
        if(File.Exists(file)) return await File.ReadAllBytesAsync(file,token);
        using var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token);
        if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength>512*1024) return null;
        var bytes=await response.Content.ReadAsByteArrayAsync(token); if(bytes.Length>512*1024) return null;
        Directory.CreateDirectory(cacheFolder); await File.WriteAllBytesAsync(file,bytes,token); return bytes;
    }
    private string? Image(JsonElement owner,int want) {
        var source=owner.TryGetProperty("album",out var album)&&album.ValueKind==JsonValueKind.Object?album:owner;
        if(!source.TryGetProperty("images",out var list)||list.ValueKind!=JsonValueKind.Array) return null;
        var options=list.EnumerateArray().Select(x=>(Url:Str(x,"url"),Width:Int(x,"width"))).Where(x=>SpotifyRules.IsImageUrl(x.Url)).ToArray();
        if(options.Length==0) return null;
        // Smallest image that is at least the wanted size; Spotify may omit dimensions (then the first one).
        var url=options.Where(x=>x.Width>=want).OrderBy(x=>x.Width).Select(x=>x.Url).FirstOrDefault()??options.OrderByDescending(x=>x.Width).First().Url!;
        var key=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url!)))[..32];
        if(images.Count>4000) images.Clear();
        images[key]=url!; return key;
    }

    // ---------- parsing ----------
    private SpotifyTrack? Track(JsonElement t) {
        if(t.ValueKind!=JsonValueKind.Object||(t.TryGetProperty("is_local",out var l)&&l.ValueKind==JsonValueKind.True)) return null;
        var uri=Str(t,"uri"); if(!SpotifyRules.IsUri(uri,"track")) return null;
        var artists=t.TryGetProperty("artists",out var a)&&a.ValueKind==JsonValueKind.Array?string.Join(", ",a.EnumerateArray().Select(x=>Str(x,"name")).OfType<string>()):"";
        var album=t.TryGetProperty("album",out var al)&&al.ValueKind==JsonValueKind.Object?Str(al,"name"):null;
        return new(uri!,Clip(Str(t,"name"),120)??"Şarkı",Clip(artists,120)??"",Clip(album,120)??"",Int(t,"duration_ms"),Image(t,160));
    }
    private static IEnumerable<JsonElement> Items(JsonDocument? doc)=>doc?.RootElement.TryGetProperty("items",out var items)==true&&items.ValueKind==JsonValueKind.Array?items.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.Object).ToArray():[];
    // Spotify sends null for unknown numbers (e.g. image width); TryGetInt32 throws on null, so check the kind first.
    private static int? Total(JsonElement owner,string name)=>owner.TryGetProperty(name,out var o)&&o.ValueKind==JsonValueKind.Object&&o.TryGetProperty("total",out var t)&&t.ValueKind==JsonValueKind.Number&&t.TryGetInt32(out var n)?n:null;
    private static string? Str(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static int Int(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out var n)?n:0;
    private static string? Clip(string? s,int max)=>string.IsNullOrWhiteSpace(s)?null:s.Length<=max?s:s[..(max-1)]+"…";
}
