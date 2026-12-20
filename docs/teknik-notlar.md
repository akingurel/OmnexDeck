# Teknik notlar

> Önceki README; tarihli derleme, ölçüm ve kabul kayıtları. Güncel durum için [PROJECT-STATUS.md](../PROJECT-STATUS.md).


Native Windows tray application and Android 7 landscape control panel. Personal first version, 2026-11-10. The active design is USB only: listener 127.0.0.1:47831, `adb -s SERIAL reverse tcp:47831 tcp:47831`. No LAN listener, browser UI, root, firewall rule or automatic startup installation.

## Build

Güncel Windows uygulaması proje ana dizinindeki **OmnexDeck.exe** dosyasıdır. Yeniden yayınlamak için PowerShell'de `./scripts/Publish-Windows.ps1` çalıştırın; tek dosyalı EXE ve yanındaki `platform-tools` güncellenir. Studio normal yetkiyle açılır; ayrı sensör okuyucusu için Windows UAC onayı çıkabilir.

Windows requires .NET SDK 10:

```powershell
dotnet run --project tests/Omnex.Core.Tests
dotnet run --project tests/Omnex.Actions.Tests
dotnet build src/Omnex.Host
dotnet build tests/Omnex.Integration
./tests/run-integration.ps1
dotnet publish src/Omnex.Host -c Release -r win-x64 --self-contained true -o dist/windows
```

Place Android platform-tools `adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`, and its `NOTICE.txt` in `dist/windows/platform-tools`. The host also detects `%LOCALAPPDATA%/Android/Sdk/platform-tools/adb.exe`.

Android: JDK 21, Android SDK platform 35/build tools 35, Gradle wrapper 8.14.3, AGP 8.13.0, Kotlin 2.2.10; no Compose/WebView. Configure ANDROID_HOME and JAVA_HOME or local.properties, then:

```powershell
cd android
./gradlew.bat assembleDebug lintDebug
```

APK: android/app/build/outputs/apk/debug/app-debug.apk. minSdk=24 (Android 7); targetSdk=35. Debug signing is for local development; public distribution needs a private release key.

## Tests and limitations

Core executable suite tests expiring/single-use pairing, five-failure lockout, token revocation, finite/null values and replay protection. Integration uses an isolated temporary identity and pinned TLS on 127.0.0.1:47832, with no real media actions. Tests require local socket access. The `--probe OUTPUT_JSON` host option reads real hardware for diagnostic use; `--integration DIR INFO` runs an isolated short-lived test instance.

Manual device QA was performed on the user's Venus E3, Android 7.0, 720×1280. Read docs/validation.md for exact results and remaining limitations.

Temperatures: LibreHardwareMonitorLib 0.9.6. GPU core/hotspot/memory readings worked on RTX 4070 SUPER. On this computer, Ryzen 7500F CPU temperature requires the installed PawnIO 2.2.0 driver and an elevated host (see acceptance below). Ordinary desktop cooling only; temperature <=0 is unavailable. Missing/stale readings never become synthetic zero. CPU load comes from Windows GetSystemTimes; RAM from GlobalMemoryStatusEx.

USB uses Android's existing USB debugging permission. Wi-Fi ADB setup is not used. Pairing uses six digits, five-minute expiry and five-attempt cap; request tokens are 256 random bits. Certificate pin is explicitly compared on the phone. App-launch actions are chosen locally with an EXE picker; the API accepts only predefined action IDs and request GUIDs. Remote requests cannot provide executable paths or arguments.

Four EXE slots are configured locally with **Telefon kısayollarını düzenle**. New settings have no Notepad/Calculator defaults; existing saved EXE choices are preserved. No auto-start or service installation. CPU readings on this computer use the administrator launcher; launched applications currently inherit this elevation. Window close minimizes to tray; explicit Exit closes the listener. The tunnel is re-created automatically within about 3 seconds after replugging for the remembered phone (or a lone Venus E3); other phones need one manual "Yenile ve bağla".

Phone 0.2: native navy/blue/coral/mint deck, top monitoring rail, eight configurable key positions, vector icon/color/title choices and persistent local profiles. Use **Düzenle** or long-press a key; an unconfigured shortcut opens its editor. Tarayıcı/Kod/Müzik/Ekran görüntüsü are visual presets until an EXE is assigned, not preinstalled integrations. Profiles change presentation/action IDs; the four EXE assignments are shared on the host.

The top-bar broom runs manual RAM cleanup: authenticated, replay-protected `memoryClean` trims working sets only for processes belonging to the host's user and nonzero session, excluding the host itself. It does not terminate applications. Results show measured total physical usage before/after and processed/skipped counts; usage may rise again. A 30-second cooldown starts when cleanup finishes. Tapping the RAM value opens live details. Missing/stale telemetry is cleared independently of command execution.

Deferred: arbitrary icon import, drag resizing, OBS/macros, microphone control, release signing. Lint warnings include deliberate custom certificate pinning, Turkish-only literal text and Android 7-compatible older APIs; do not interpret lint completion as zero warnings.

## Dependencies

LibreHardwareMonitor: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor (MPL-2.0; unmodified).
.NET: https://github.com/dotnet (runtime components include their notices/licenses).
Kotlin: https://github.com/JetBrains/kotlin (Apache-2.0).
Android platform-tools: official Android SDK installation; keep NOTICE.txt with the local binary bundle.

No user tokens, certificate keys, device screenshots or build caches belong in the source archive.

## CPU temperature acceptance — follow-up, 2026-11-10
The user explicitly approved the driver installation. Official PawnIO 2.2.0 setup SHA-256 1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032 matched the published WinGet manifest, Authenticode status Valid (namazso). Installation exited 0; PawnIO driver is Running. A standard-user probe still could not read CPU temperature; an elevated read-only probe returned Core (Tctl/Tdie) 67.38 C and CCD1 69.62 C. The actual desktop host was restarted elevated and the real Venus E3 UI then showed CPU 67 C, Core (Tctl/Tdie) 67 C and CCD1 66 C. This resolves the earlier CPU-driver/temperature limitation on this computer. No APK change was required. The Windows package now includes OmnexDeck-Yonetici.cmd to request UAC elevation on subsequent starts. Existing default/allowlisted application launches consequently inherit the host's elevated context. No OS security policy or network binding was changed.

## Secondary windows — 2026-11-12
Current local delivery: Android 0.3.0 (3), full-screen native secondary sheets and tabbed Windows panel. See PROJECT-STATUS.md and docs/validation.md for evidence and limitations. Old ZIP archives predate this revision; use outputs/OmnexDeck-Android7.apk and outputs/OmnexDeck-Windows.

## Spotify — 2026-12-18
Optional, user-approved. Studio › Ses ve medya › SPOTIFY: paste the Client ID of your own Spotify developer app (Redirect URI `http://127.0.0.1:47835/callback`, Web API) and sign in in the browser. PKCE, no client secret. The temporary plain-HTTP loopback listener on 47835 exists only during sign-in. The host talks to `accounts.spotify.com`/`api.spotify.com` and Spotify image CDNs; the phone stays USB-only and only receives playlists, tracks, cover art (by opaque host key) and player state. Tokens are DPAPI-protected (`spotify.bin`), excluded from deck backups; "Bağlantıyı kes" deletes them. Spotify's Personal (development) tier requires the app owner to have Premium. Player state is polled every 4 s only while the phone's Spotify panel is open; 429 Retry-After is honoured.
