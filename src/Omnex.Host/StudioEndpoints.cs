using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Omnex.Core;
using System.Text.Json;

namespace Omnex.Host;
public static class StudioEndpoints
{
    public static void Map(WebApplication app,StudioServices studio,ReplayGuard replay)
    {
        app.MapGet("/v2/workspace",()=>Results.Json(studio.Store.Read(),WorkspaceJson.OptionsNoIndent));
        app.MapGet("/v2/status",()=>Results.Json(studio.Status(),WorkspaceJson.OptionsNoIndent));
        app.MapGet("/v2/catalog",()=>Results.Json(new {items=studio.Catalog.Items.Select(a=>new{a.Id,a.Name,a.Kind,panel=StudioServices.PanelFor(a)})}));
        app.MapGet("/v2/icon/{id}",(string id)=> {
            var path=studio.IconFile(id);if(path is null||new FileInfo(path).Length>256*1024)return Results.NotFound();
            return Results.Json(new{png=Convert.ToBase64String(File.ReadAllBytes(path))});
        });
        app.MapPost("/v2/workspace/save",(SaveWorkspaceRequest request,HttpContext ctx)=> {
            if(!replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString()))return Error(new InvalidOperationException("İstek kimliği eksik veya daha önce kullanıldı; yeni bir işlem başlatın."),409);
            try {if(request.Document is null)throw new ArgumentException("Profil verisi eksik.");return Results.Json(studio.Save(request.Document,request.ExpectedRevision,fromPhone:true),WorkspaceJson.OptionsNoIndent);}
            catch(WorkspaceConflictException ex){return Error(ex,409);}catch(ArgumentException ex){return Error(ex,400);}catch(Exception){return Error(new IOException("Profil kaydedilemedi; önceki kayıt korunuyor."),500);}
        });
        app.MapPost("/v2/workspace/import",(LegacyWorkspaceRequest request,HttpContext ctx)=> {
            if(!replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString()))return Error(new InvalidOperationException("İstek kimliği eksik veya daha önce kullanıldı; yeni bir işlem başlatın."),409);
            try {return Results.Json(studio.Import(request.Profiles.GetRawText(),request.SelectedId??""),WorkspaceJson.OptionsNoIndent);}
            catch(WorkspaceConflictException ex){return Error(ex,409);}catch(Exception ex) when(ex is ArgumentException or JsonException or InvalidOperationException or InvalidDataException){return Error(new ArgumentException("Eski profil verisi geçersiz; telefon kaydı korunuyor."),400);}
        });
        app.MapPost("/v2/execute/{id}",async(string id,HttpContext ctx)=> {
            if(!replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString()))return Error(new InvalidOperationException("İstek kimliği eksik veya daha önce kullanıldı; yeni bir işlem başlatın."),409);
            var tile=studio.Store.Read().Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles).FirstOrDefault(t=>t.Id==id);
            if(tile is null)return Results.NotFound();
            try{return Results.Json(await studio.Executor.ExecuteAsync(tile.Action),WorkspaceJson.OptionsNoIndent);}
            catch(ActionBusyException ex){return Error(ex,429);}catch(ArgumentException ex){return Error(ex,400);}catch(Exception ex){return Error(new InvalidOperationException(ex.Message),500);}
        });
        app.MapPost("/v2/system/{action}",async(string action,SystemActionRequest request,HttpContext ctx)=> {
            if(!replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString()))return Error(new InvalidOperationException("İstek kimliği eksik veya daha önce kullanıldı; yeni bir işlem başlatın."),409);
            try{return Results.Json(await studio.SystemAction(action,request),WorkspaceJson.OptionsNoIndent);}
            catch(ActionBusyException ex){return Error(ex,429);}catch(ArgumentException ex){return Error(ex,400);}catch(Exception ex){return Error(new InvalidOperationException(ex.Message),500);}
        });
    }
    /// <summary>Fixed Spotify routes. The phone sends only ids/URIs validated host-side; tokens never leave the PC.</summary>
    public static void MapSpotify(WebApplication app,StudioServices studio,ReplayGuard replay)
    {
        var spotify=studio.Spotify;
        async Task<IResult> Run(Func<Task<object?>> work) {
            try { return Results.Json(await work(),WorkspaceJson.OptionsNoIndent); }
            catch(SpotifyException ex) { return Error(ex,ex.Status is >=400 and <600?ex.Status==401?409:ex.Status:502); }
            catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or FileNotFoundException) { return Error(new InvalidOperationException("Spotify bu bilgisayarda açılamadı; uygulamanın kurulu olduğunu kontrol edin."),502); }
            catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException) { return Error(new InvalidOperationException("Spotify'a ulaşılamadı; bilgisayarın internet bağlantısını kontrol edin."),502); }
            catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(),"OmnexDeck-spotify.log"),$"{DateTime.Now:s} {ex}\n"); } catch(IOException) { }
                return Error(new InvalidOperationException("Spotify yanıtı beklenen biçimde değil; ayrıntı %TEMP%\\OmnexDeck-spotify.log dosyasında."),502);
            }
        }
        bool Fresh(HttpContext ctx)=>replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString());
        IResult Replay()=>Error(new InvalidOperationException("İstek kimliği eksik veya daha önce kullanıldı; yeni bir işlem başlatın."),409);
        app.MapGet("/v2/spotify/player",()=>Run(async()=>await spotify.Player()));
        app.MapGet("/v2/spotify/playlists",(bool? refresh)=>Run(async()=>new { items=await spotify.Playlists(refresh==true) }));
        app.MapGet("/v2/spotify/playlist/{id}",(string id)=>Run(async()=>new { items=await spotify.PlaylistItems(id) }));
        app.MapGet("/v2/spotify/recent",()=>Run(async()=>new { items=await spotify.Recent() }));
        app.MapGet("/v2/spotify/search",(string? q)=>Run(async()=>new { items=await spotify.Search(q??"") }));
        app.MapGet("/v2/spotify/queue",()=>Run(async()=>new { items=await spotify.Queue() }));
        app.MapPost("/v2/spotify/queue",(SpotifyLikeRequest request,HttpContext ctx)=>!Fresh(ctx)?Task.FromResult(Replay()):Run(async()=>{ await spotify.AddToQueue(request.TrackUri??""); return new { ok=true,message="Sıraya eklendi." }; }));
        app.MapGet("/v2/spotify/liked",()=>Run(async()=>new { items=await spotify.Liked() }));
        app.MapGet("/v2/spotify/top",()=>Run(async()=>new { items=await spotify.Top() }));
        app.MapPost("/v2/spotify/like",(SpotifyLikeRequest request,HttpContext ctx)=>!Fresh(ctx)?Task.FromResult(Replay()):Run(async()=>{ await spotify.SetLiked(request.TrackUri??"",request.Liked); return new { ok=true,message=request.Liked?"Beğenilenlere eklendi.":"Beğenilenlerden çıkarıldı." }; }));
        // Cast to Delegate: a lambda taking only HttpContext would otherwise bind as a RequestDelegate and drop the result.
        app.MapPost("/v2/spotify/launch",(Delegate)((HttpContext ctx)=>!Fresh(ctx)?Task.FromResult(Replay()):Run(()=>{ studio.LaunchSpotify(); return Task.FromResult<object?>(new { ok=true,message="Spotify açılıyor." }); })));
        app.MapGet("/v2/spotify/image/{key}",async(string key)=> {
            try { return await spotify.ImageBytes(key,studio.SpotifyImageFolder) is { } bytes?Results.Json(new { data=Convert.ToBase64String(bytes) }):Results.NotFound(); }
            catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or IOException) { return Results.NotFound(); }
        });
        app.MapPost("/v2/spotify/play",(SpotifyPlayRequest request,HttpContext ctx)=>!Fresh(ctx)?Task.FromResult(Replay()):Run(async()=>{ await spotify.Play(request.ContextUri,request.TrackUri); return new { ok=true,message="Spotify'da çalınıyor." }; }));
        app.MapPost("/v2/spotify/control/{command}",(string command,SpotifyControlRequest request,HttpContext ctx)=>!Fresh(ctx)?Task.FromResult(Replay()):Run(async()=>{ await spotify.Control(command,request.Value); return new { ok=true }; }));
    }
    private static IResult Error(Exception exception,int status)=>Results.Json(new{error=exception.Message},statusCode:status);
}
public sealed class SaveWorkspaceRequest {public long ExpectedRevision{get;set;}public WorkspaceDocument? Document{get;set;}}
public sealed class LegacyWorkspaceRequest {public JsonElement Profiles{get;set;}public string? SelectedId{get;set;}}


public sealed class SpotifyPlayRequest {public string? ContextUri{get;set;}public string? TrackUri{get;set;}}
public sealed class SpotifyControlRequest {public string? Value{get;set;}}
public sealed class SpotifyLikeRequest {public string? TrackUri{get;set;}public bool Liked{get;set;}}
