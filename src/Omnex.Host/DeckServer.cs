using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Omnex.Core;
using System.Security.Authentication;
using System.Net;

namespace Omnex.Host;
public sealed class DeckServer(Identity identity,Sensors sensors,Actions actions,StudioServices? studio=null)
{
    public const int Port=47831;
    public PairingGate Gate { get; }=new();
    private WebApplication? app;
    private readonly ReplayGuard replay=new();
    private readonly object authSync=new();
    private readonly MemoryCleaner memoryCleaner=new();
    public async Task Start(int port=Port) {
        var token=identity.LoadToken(); if(token!=null) Gate.Restore(token);
        var builder=WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders(); builder.Logging.AddSimpleConsole(options=>options.SingleLine=true); builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(options=> {
            options.Limits.MaxRequestBodySize=512*1024;
            options.Limits.MaxConcurrentConnections=12;
            options.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(10);
            options.Limits.KeepAliveTimeout=TimeSpan.FromSeconds(15);
            options.Listen(IPAddress.Loopback,port,listen=>listen.UseHttps(identity.Certificate,https=>https.SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13));
        });
        app=builder.Build();
        app.Use(async(ctx,next)=> {
            ctx.Response.Headers.CacheControl="no-store";
            if(ctx.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote)) { ctx.Response.StatusCode=403; return; }
            if(ctx.Request.Path!="/v1/pair") {
                var auth=ctx.Request.Headers.Authorization.ToString();
                if(!auth.StartsWith("Bearer ",StringComparison.Ordinal)||!Gate.Authorize(auth[7..])) { ctx.Response.StatusCode=401; return; }
            }
            await next(ctx);
        });
        app.MapPost("/v1/pair",(PairRequest request)=> {
            lock(authSync) {
                var paired=Gate.Pair(request.Code??"");
                if(paired==null) return Results.Json(new { error="Kod yanlış, süresi dolmuş veya eşleştirme kapalı." },statusCode:403);
                try { identity.SaveToken(paired); }
                catch { Gate.Revoke(); return Results.StatusCode(500); }
                return Results.Json(new { token=paired,computer=Environment.MachineName });
            }
        });
        app.MapGet("/v1/status",()=> {
            var sample=sensors.Latest;
            return Results.Json(new { sample.SampledAt,sample.Computer,sample.CpuLoad,sample.MemoryLoad,sample.Sensors,sample.Warning,sampleAgeSeconds=(DateTimeOffset.UtcNow-sample.SampledAt).TotalSeconds });
        });
        app.MapGet("/v1/actions",()=>Results.Json(actions.List()));
        app.MapPost("/v1/actions/{id}",async Task<IResult> (string id,HttpContext ctx)=> {
            if(!actions.Known(id)) return Results.NotFound();
            if(!replay.Accept(ctx.Request.Headers["X-Request-Id"].ToString())) return Results.Conflict();
            try {
                if(id=="memoryClean") {
                    var result=await Task.Run(memoryCleaner.TryClean);
                    return result==null
                        ? Results.Json(new { error="RAM temizliği sürüyor veya yeniden denemek için 30 saniye beklemelisiniz." },statusCode:429)
                        : Results.Ok(new { ok=true,result });
                }
                actions.Run(id); return Results.Ok(new { ok=true });
            }
            catch(Exception) { return Results.Json(new { error="Komut çalıştırılamadı." },statusCode:500); }
        });
        if(studio is not null) { StudioEndpoints.Map(app,studio,replay); StudioEndpoints.MapSpotify(app,studio,replay); }
        await app.StartAsync();
    }
    public void Revoke() { lock(authSync) { Gate.Revoke(); identity.ForgetToken(); } }
    public async Task Stop() { if(app!=null) { using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5)); await app.StopAsync(timeout.Token).ConfigureAwait(false); await app.DisposeAsync().ConfigureAwait(false); } }
}
public record PairRequest(string? Code);

