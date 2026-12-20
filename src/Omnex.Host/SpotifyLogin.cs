using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
namespace Omnex.Host;

/// <summary>
/// One-shot PKCE sign-in. A plain-HTTP listener on 127.0.0.1:47835 exists only while the browser sign-in is pending
/// (user-approved exception, 2026-12-18); it accepts one callback with the matching state and closes after it or after 3 minutes.
/// </summary>
public static class SpotifyLogin
{
    public static async Task Run(SpotifyClient client,string clientId,CancellationToken cancel) {
        if(!SpotifyRules.IsClientId(clientId)) throw new SpotifyException("Client ID 32 karakterlik bir kimlik olmalı (Developer Dashboard › uygulamanız › Settings).");
        var (verifier,challenge)=SpotifyRules.Pkce(); var state=SpotifyRules.NewState();
        var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder=WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,SpotifyRules.CallbackPort));
        await using var app=builder.Build();
        app.MapGet("/callback",(HttpContext ctx)=> {
            var q=ctx.Request.Query;
            if(q["state"]!=state) return Page("Bu giriş isteği Omnex Deck'ten gelmiyor. Pencereyi kapatıp Studio'dan yeniden deneyin.",false);
            if(q["error"].ToString() is { Length:>0 } error) { result.TrySetException(new SpotifyException(error=="access_denied"?"Spotify girişi iptal edildi.":"Spotify girişi reddedildi: "+error)); return Page("Spotify girişi tamamlanmadı. Studio'ya dönebilirsiniz.",false); }
            if(q["code"].ToString() is not { Length:>0 and <2048 } code) return Page("Spotify geçerli bir giriş kodu göndermedi.",false);
            result.TrySetResult(code); return Page("Omnex Deck Spotify'a bağlandı. Bu sekmeyi kapatabilirsiniz.",true);
        });
        try { await app.StartAsync(cancel); }
        catch(IOException ex) when(ex.InnerException is SocketException or AddressInUseException) { throw new SpotifyException($"127.0.0.1:{SpotifyRules.CallbackPort} kullanımda; o portu kullanan programı kapatıp yeniden deneyin."); }
        try {
            Process.Start(new ProcessStartInfo(SpotifyRules.AuthorizeUrl(clientId,challenge,state)) { UseShellExecute=true });
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel); timeout.CancelAfter(TimeSpan.FromMinutes(3));
            string code;
            try { code=await result.Task.WaitAsync(timeout.Token); }
            catch(OperationCanceledException) when(!cancel.IsCancellationRequested) { throw new SpotifyException("Spotify girişi 3 dakika içinde tamamlanmadı; yeniden deneyin."); }
            await Task.Delay(300,CancellationToken.None); // let the browser receive the confirmation page
            await client.Exchange(clientId,code,verifier,cancel);
        } finally { await app.StopAsync(CancellationToken.None); }
    }
    private static IResult Page(string message,bool ok)=>Results.Content(
        $"<!doctype html><meta charset=utf-8><title>Omnex Deck</title><body style=\"font:18px Segoe UI,sans-serif;background:#071126;color:#eef3ff;display:grid;place-items:center;height:90vh\"><p style=\"max-width:520px;text-align:center\"><b style=\"color:{(ok?"#5ee6b5":"#ff6b6b")}\">{(ok?"Bağlandı":"Tamamlanmadı")}</b><br><br>{WebUtility.HtmlEncode(message)}</p>",
        "text/html; charset=utf-8");
}
