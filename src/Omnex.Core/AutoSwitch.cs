using System.Text.RegularExpressions;
namespace Omnex.Core;

/// <summary>Rules for switching the phone page by the Windows foreground application.</summary>
public static partial class AutoSwitchRules
{
    public const int MaxAppsPerPage=8;
    /// <summary>Shell surfaces that briefly take focus (taskbar, Start, search, lock screen, Omnex itself). They never change the page.</summary>
    public static readonly HashSet<string> Transient=new(StringComparer.Ordinal) {
        "omnexdeck.exe","explorer.exe","searchhost.exe","searchapp.exe","startmenuexperiencehost.exe","shellexperiencehost.exe",
        "lockapp.exe","textinputhost.exe","applicationframehost.exe","shellhost.exe","dwm.exe"
    };
    [GeneratedRegex("^[a-z0-9][a-z0-9 _.()+-]{0,63}\\.exe$")] private static partial Regex ProcessPattern();
    /// <summary>Canonical lower-case file name, or null when the input is not a plain executable name.</summary>
    public static string? Normalize(string? name) {
        if(string.IsNullOrWhiteSpace(name)) return null;
        var file=Path.GetFileName(name.Trim()).ToLowerInvariant();
        if(!file.EndsWith(".exe",StringComparison.Ordinal)) file+=".exe";
        return IsProcessName(file)?file:null;
    }
    public static bool IsProcessName(string? value)=>value is not null&&ProcessPattern().IsMatch(value);
    /// <summary>Pages (at most one per profile) that list <paramref name="process"/>.</summary>
    public static string[] PagesFor(WorkspaceDocument document,string? process) =>
        process is null?[]:document.Profiles.Select(p=>p.Pages.FirstOrDefault(page=>page.AutoApps.Contains(process))?.Id).OfType<string>().ToArray();
}

/// <summary>Remembers the last meaningful foreground application, ignoring transient shell focus.</summary>
public sealed class ForegroundTracker
{
    public string? Current { get; private set; }
    /// <summary>Feeds the raw foreground process name; returns the effective application.</summary>
    /// <param name="isRunning">Whether a process with this file name still runs; a closed app is not kept behind shell focus.</param>
    public string? Observe(string? process,ISet<string> mapped,Func<string,bool>? isRunning=null) {
        var name=AutoSwitchRules.Normalize(process);
        // A transient surface (or no window) keeps the previous app unless the user explicitly mapped it (e.g. File Explorer)
        // and only while that app is still open: closing VS Code onto the desktop returns the phone.
        if(name is null||(AutoSwitchRules.Transient.Contains(name)&&!mapped.Contains(name))) {
            if(Current is not null&&isRunning is not null&&!isRunning(Current)) Current=null;
            return Current;
        }
        return Current=name;
    }
}
