using System.Text.Json;
namespace Omnex.Host;

public record UsbDevice(string Serial,string Model) { public override string ToString()=>$"{Model.Replace('_',' ')} · {Serial}"; }

/// <summary>Pure decisions for automatic USB reconnection. Never picks an unknown phone on its own.</summary>
public static class UsbAutoPolicy
{
    public const string DefaultModel="Venus_E3";
    /// <summary>The remembered serial wins; without one, only a single phone of the default model is chosen.</summary>
    public static UsbDevice? Choose(IReadOnlyList<UsbDevice> found,string? remembered) {
        if(!string.IsNullOrEmpty(remembered)) return found.FirstOrDefault(d=>d.Serial==remembered);
        var matches=found.Where(d=>d.Model==DefaultModel).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    /// <summary>Parses `adb reverse --list`; works for both "UsbFfs" and "(reverse)" prefixes.</summary>
    public static bool HasReverse(string listOutput,int port) =>
        listOutput.Split('\n').Any(line=>line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries) is var p && p.Length>=3 && p[^2]==$"tcp:{port}" && p[^1]==$"tcp:{port}");
}

/// <summary>Remembers the serial of the last phone the user connected. Serial only; no secrets.</summary>
public sealed class UsbMemory(string folder)
{
    private string File => Path.Combine(folder,"usb.json");
    public string? Load() {
        try { return System.IO.File.Exists(File)?JsonSerializer.Deserialize<Saved>(System.IO.File.ReadAllText(File))?.Serial:null; }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
    public void Save(string serial) {
        try { Directory.CreateDirectory(folder); var tmp=File+".tmp"; System.IO.File.WriteAllText(tmp,JsonSerializer.Serialize(new Saved(serial))); System.IO.File.Move(tmp,File,true); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { /* remembering is best-effort */ }
    }
    private sealed record Saved(string Serial);
}
