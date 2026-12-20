using System.Text.Json;
namespace Omnex.Core;
/// <summary>Phone edits may reuse host-approved powerful bindings, but cannot author new keystroke programs or filesystem targets.</summary>
public static class RemoteEditPolicy
{
    /// <summary>Automatic page switching is authored only in Windows Studio: a phone save keeps the host's mapping for existing pages and adds none.</summary>
    public static void KeepHostOnly(WorkspaceDocument candidate,WorkspaceDocument baseline)
    {
        var host=baseline.Profiles.SelectMany(p=>p.Pages).ToDictionary(p=>p.Id,p=>p.AutoApps,StringComparer.Ordinal);
        foreach(var page in candidate.Profiles.SelectMany(p=>p.Pages)) page.AutoApps=host.TryGetValue(page.Id,out var apps)?[..apps]:[];
    }
    public static void Validate(WorkspaceDocument candidate,WorkspaceDocument baseline)
    {
        static string Key(ActionDefinition action)=>JsonSerializer.Serialize(action,WorkspaceJson.OptionsNoIndent);
        var approved=baseline.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles).Select(t=>Key(t.Action)).ToHashSet(StringComparer.Ordinal);
        foreach(var tile in candidate.Profiles.SelectMany(p=>p.Pages).SelectMany(p=>p.Tiles)) {
            if(tile.Action.Kind is "hotkey" or "sequence" or "folder" or "legacyApp" && !approved.Contains(Key(tile.Action)))
                throw new ArgumentException("Yeni klavye kısayolu, çoklu eylem veya klasör atamasını Windows Studio'da oluşturun. Telefonda mevcut atamayı, adı, simgeyi ve rengi düzenleyebilirsiniz.");
        }
    }
}
