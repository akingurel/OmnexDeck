namespace Omnex.Core;

/// <summary>
/// Picks the one temperature shown as "CPU" / "GPU". A GPU reports core, hot spot and memory junction; the usual
/// "GPU temperature" (NVIDIA driver, MSI Center) is the core. The hottest sensor must never stand in for it.
/// The phone applies the same rule in SensorMath.primaryTemperature.
/// </summary>
public static class PrimaryTemperature
{
    private static readonly string[] Gpu=["GPU Core","GPU Package"];
    private static readonly string[] Cpu=["CPU Package","Core (Tctl/Tdie)","Core (Tdie)","Core (Tctl)"];
    private static readonly string[] Ignored=["resolution","limit","threshold"];
    private static readonly string[] NotCore=["hot spot","hotspot","junction","memory"];
    public static float? Select(string kind,IEnumerable<(string Name,float? Value)> temperatures) {
        bool gpu=kind.StartsWith("Gpu",StringComparison.Ordinal);
        var valid=temperatures.Where(t=>t.Value is { } v&&float.IsFinite(v)&&v>0&&!Has(t.Name,Ignored)).ToArray();
        foreach(var name in gpu?Gpu:Cpu) {
            var match=valid.Where(t=>t.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(match.Length>0) return match.Max(t=>t.Value); // several GPUs: the warmer core, like the load reading
        }
        // Unknown naming: a GPU never falls back to hot spot/memory; without a core sensor it is "not readable".
        return valid.Where(t=>!gpu||!Has(t.Name,NotCore)).Select(t=>t.Value).DefaultIfEmpty(null).Max();
    }
    private static bool Has(string name,string[] words)=>words.Any(w=>name.Contains(w,StringComparison.OrdinalIgnoreCase));
}
