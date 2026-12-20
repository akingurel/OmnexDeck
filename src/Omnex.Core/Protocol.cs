using System.Net;
using System.Security.Cryptography;
using System.Text;
namespace Omnex.Core;

public sealed class PairingGate(Func<DateTimeOffset>? clock = null)
{
    private readonly object sync = new();
    private readonly Func<DateTimeOffset> now = clock ?? (() => DateTimeOffset.UtcNow);
    private string? code, token;
    private DateTimeOffset expires;
    private int failures;
    public bool IsOpen { get { lock(sync) return code!=null && now()<expires && failures<5; } }
    public string Open() { lock(sync) { code=RandomNumberGenerator.GetInt32(100000,1000000).ToString(); expires=now().AddMinutes(5); failures=0; return code; } }
    public string? Pair(string candidate) { lock(sync) {
        if(code is null || now()>=expires || failures>=5) return null;
        if(!Same(code,candidate)) { failures++; return null; }
        code=null; token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); return token;
    } }
    public bool Authorize(string? candidate) { lock(sync) { return token != null && candidate != null && Same(token,candidate); } }
    public void Restore(string candidate) { lock(sync) { if(candidate.Length==64 && candidate.All(Uri.IsHexDigit)) token=candidate; } }
    public void Revoke() { lock(sync) { token=null; code=null; } }
    private static bool Same(string a,string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a),Encoding.UTF8.GetBytes(b));
}
public static class SensorValue {
    public static float? Clean(float? value) => value.HasValue && float.IsFinite(value.Value) ? value : null;
    // Ordinary air/water-cooled desktop profile: zero/negative readings can be a failed driver read.
    // Sub-zero cooling is deliberately unsupported; preserve zero for load and stopped fans via Clean.
    public static float? Temperature(float? value) => Clean(value) is > 0 ? value : null;
}
public static class LocalNetwork {
    public static bool Allows(string address) {
        if(!IPAddress.TryParse(address,out var ip)) return false;
        if(ip.IsIPv4MappedToIPv6) ip=ip.MapToIPv4();
        if(IPAddress.IsLoopback(ip)) return true;
        var b=ip.GetAddressBytes();
        return b.Length==4 && (b[0]==10 || (b[0]==172 && b[1]>=16 && b[1]<=31) || (b[0]==192 && b[1]==168));
    }
}
public sealed class ReplayGuard(Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> now=clock ?? (()=>DateTimeOffset.UtcNow);
    private readonly Dictionary<Guid,DateTimeOffset> entries=new();
    public bool Accept(string id) { lock(entries) {
        if(!Guid.TryParse(id,out var key)) return false;
        var time=now(); foreach(var old in entries.Where(x=>time-x.Value>=TimeSpan.FromMinutes(1)).Select(x=>x.Key).ToArray()) entries.Remove(old);
        if(entries.ContainsKey(key) || entries.Count>=1024) return false;
        entries.Add(key,time); return true;
    } }
}
