namespace Omnex.Core;

/// <summary>Use the Windows user's registered data directory, never the launcher or EXE directory.</summary>
public static class UserDataPath
{
    public static string Resolve(string userProfile,string? registeredLocalAppData) {
        if(!Path.IsPathFullyQualified(userProfile)||userProfile.Contains("#!sandbox",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Kalıcı Windows kullanıcı klasörü belirlenemedi; yeni boş düzen oluşturulmadı.");
        var local=registeredLocalAppData?.Replace("%USERPROFILE%",userProfile,StringComparison.OrdinalIgnoreCase);
        if(string.IsNullOrWhiteSpace(local)||local.Contains('%')||local.Contains("#!sandbox",StringComparison.OrdinalIgnoreCase)||!Path.IsPathFullyQualified(local))
            local=Path.Combine(userProfile,"AppData","Local");
        return Path.Combine(Path.GetFullPath(local),"OmnexDeck");
    }
}
