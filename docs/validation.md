# Validation — 2026-11-10

## Passed
- Core behavior suite: 10/10. Initial missing implementations failed; implemented pairing/expiry/lockout/revocation, finite/null values and replay guard passed. Added CPU-zero regression test failed before its fix, then passed.
- Actual pinned-HTTPS integration suite against the final self-contained Windows executable: 12/12. Unauthorized and invalid-token reads rejected; wrong/single-use pairing handled; current sensor payload schema checked; zero temperatures excluded; six actions listed; arbitrary action and missing request ID rejected; wrong TLS pin fails.
- Windows .NET 10 win-x64 self-contained Release publish succeeded. NuGet restore with network access succeeded. Earlier sandboxed restore/audit attempts could not reach nuget.org; final release restore/publish succeeded.
- Android assembleDebug and lintDebug succeeded. Lint: 0 errors, 16 warnings (custom pinned trust manager, Turkish-only strings, fixed landscape and compatibility/style notices). Deprecated fullscreen/status APIs intentionally support Android 7; this is not a zero-warning release.
- Actual Venus E3: Android 7.0, physical 720×1280 display. APK installed, opened, paired and displayed live hardware readings through USB.
- User's Samsung device was discovered but not modified.
- Normal desktop host's actual listening endpoint was observed as 127.0.0.1:47831. No LAN binding or firewall rule was created. An attempted OS-table assertion for a temporary isolated integration process could not observe that process's socket despite successful TLS requests; that environment-dependent assertion was removed, not counted as a pass. Normal desktop binding was checked separately.
- USB tunnel removed for 8 seconds: stale data cleared. Tunnel restored: phone automatically returned to live data.
- Windows host restarted from published output folder: saved phone pairing persisted and phone reconnected.
- Phone Calculator action launched Windows Calculator; live client stayed connected afterward.
- Android crash buffer showed no app crash during device checks.
- Actual screenshot reviewed. Initial GPU label/value clipping corrected with shorter labels, smaller single-line values and immersive fullscreen; final screenshot has readable cards and six buttons. Sensor details intentionally scroll.
- Independent read-only code review found a UI-thread shutdown deadlock risk; Stop awaits now use ConfigureAwait(false), and final MainForm uses asynchronous closing.

## Not verified / remaining
- CPU temperature: Ryzen 7500F gave zero without a usable low-level sensor driver. Displayed unavailable. No PawnIO driver/service was detected in the performed checks; driver installation and CPU temperature acceptance remain open.
- GPU core/hotspot/memory temperatures were read from RTX 4070 SUPER; other GPU/hardware combinations untested.
- Volume/media keys are implemented; audio output effects and all external player combinations were not independently measured.
- EXE picker opens; saving a custom app selection was not completed during GUI automation. Default Calculator action was verified end-to-end.
- Shutdown UI automation could not complete because the automation runtime lacked input geometry. The asynchronous shutdown fix was reviewed and compiled, but tray/Exit behavior under in-flight requests still needs a manual acceptance check.
- Physical cable removal/reinsertion was simulated by removing/reinstating the exact ADB reverse mapping; a real unplug test remains useful.
- Public release signing, battery-long-duration soak test and automatic reconnect after physical replug are out of scope for 0.1. Press USB bağla after replugging.

## Decisions
- USB replaced Wi-Fi at the user's explicit request. Fixed loopback host/phone transport, no firewall exceptions.
- Sensor temperature <=0 is unavailable for this ordinary desktop-cooling use case; exotic sub-zero cooling is unsupported.
- CPU driver installation deferred rather than changing Windows driver/security state implicitly.
- Development APK and unsigned self-contained Windows folder delivered as a personal first version.

## CPU temperature acceptance — follow-up, 2026-11-10
The user explicitly approved the driver installation. Official PawnIO 2.2.0 setup SHA-256 1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032 matched the published WinGet manifest, Authenticode status Valid (namazso). Installation exited 0; PawnIO driver is Running. A standard-user probe still could not read CPU temperature; an elevated read-only probe returned Core (Tctl/Tdie) 67.38 C and CCD1 69.62 C. The actual desktop host was restarted elevated and the real Venus E3 UI then showed CPU 67 C, Core (Tctl/Tdie) 67 C and CCD1 66 C. This resolves the earlier CPU-driver/temperature limitation on this computer. No APK change was required. The Windows package now includes OmnexDeck-Yonetici.cmd to request UAC elevation on subsequent starts. Existing default/allowlisted application launches consequently inherit the host's elevated context. No OS security policy or network binding was changed.

## Phone redesign and RAM action — 2026-11-11

- Android 0.2.0 (2) and self-contained Windows package installed/updated on the same verified Venus E3 / existing host identity. Delivered APK and EXE are under outputs; previous package backup under outputs/backup-before-redesign.
- First phone rendering was rejected by user for lack of visual fidelity. Canvas cards, logo, icon scale, two-line play title, circle/arcs, full-color unconfigured presets and top-bar broom were implemented and checked on the actual 1280x720 display (density override 360).
- Core 10/10; Actions + memory policy/cooldown/budget/disposal 30/30; final self-contained pinned HTTPS integration 16/16. Android unit tests 3/3, assembleDebug/lintDebug successful, lint 0 errors / 33 warnings.
- Eight local configurable positions and persistent profile CRUD. A temporary QA profile and long custom audio label survived force-stop/relaunch; screenshot confirmed no clipping. Temporary profile was deleted and Masaüstü restored.
- Manual broom cleanup completed through real pinned USB API. Result dialog: total physical use 20.09 GB before, 18.68 GB after; rounded difference 1.40 GB lower; 434 processed / 166 skipped. Measurement includes unrelated system activity; not proof of lasting savings or speed improvement. First attempt exposed too-short client timeout; final sweep budget is 8 seconds between native calls, cleanup read timeout 60 seconds and cooldown 30 seconds after completion.
- Cleaner checks same token SID and positive token session as host from the exact handle passed to EmptyWorkingSet, excludes host, never terminates processes. Native runtime exercised by the final phone invocation; unit tests use fake workers and fake disposable candidates.
- RAM details were kept open while only this device's reverse mapping was removed for 12 seconds. Numeric readings disappeared and cleanup button disabled. Mapping restored in finally; fresh readings and USB-connected status returned. Independent UI freshness watchdog clears stale readings after 10 seconds even while a command occupies the network worker.
- Final current-PID Android crash buffer empty. Final screen captured outputs/qa-redesign/delivered.png; RAM result outputs/qa-redesign/ram-result.png; persistence and stale-detail XML/screenshots in same folder.
- Remaining: physical unplug/battery soak, release signing, audible media effects and Windows picker-to-launch user-app acceptance not performed. Custom shortcut presets are unassigned until a local EXE is selected.
- Implementation/API source: https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-emptyworkingset ; working-set semantics: https://learn.microsoft.com/en-us/windows/win32/memory/working-set .

## 2026-11-12 — secondary-window revision
# Omnex Deck — güncel durum (12 Kasım 2026)

## 0.3.0 pencere yenilemesi
- Android versionCode 3 gerçek Venus E3'e kuruldu; teslim APK'sı güncellendi. Ana CPU/GPU/RAM/süpürge ve sekiz tuş yerleşimi korundu.
- Tam ekran yerel tuş editörü: Ad/Eylem/Simge/Renk sekmeleri, taslak önizleme, 10 simge/4 renk. Profil, bağlantı, CPU/GPU, bellek ve sonuç pencereleri aynı tasarım dilinde.
- Windows paneli kalıcı sistem özeti ve Bağlantı/Sensörler/Kısayollar bölümlerine ayrıldı. Güncel host teslim klasöründen çalışıyor. Eşleştirme kodu kapanınca sayaç da kapanır; başlangıç hatası Bağlantı bölümünde görünür.
- Fable 5.2 ve Opus 5.5 orta eforla kullanıldı; bağımsız kaynak incelemesindeki altı bulgu giderildi. İnceleme: outputs/qa-polish/fable-review.md.
- Bu tur: Core 11/11, Actions 30/30, gerçek pinli HTTPS 16/16, Android 5/5. Android assembleDebug/lintDebug başarılı; lint 0 hata / 40 uyarı. Windows derleme 0 hata / 0 uyarı.
- Cihazda 10 simge/4 renk görünümü, klavye açık Kaydet/Vazgeç, taslak iptali ve yeniden açılışta profil/tuş kaydı doğrulandı. Kanıtlar outputs/qa-polish/final-*.png ve XML dosyalarında.
- Bellek penceresinde USB tüneli 12 saniye kesilince değerler kaldırıldı ve temizleme pasifleşti; tünel geri kuruldu. RAM işlemi sırasında Home'a çıkılıp dönüldüğünde sonuç korundu: 22,42 GB → 17,37 GB; 340 işlenen / 165 atlanan. Bu yalnız test anı ölçümüdür.
- Windows görsel kabulü tamamlanmadı: masaüstü kontrol izni zaman aşımına uğradı. Yeniden eşleştirme, gerçek EXE açma ve ses çıkışı bu tur test edilmedi.
- Önceki sürüm yedeği: outputs/backup-before-polish. Eski ZIP arşivleri güncel değil; outputs altındaki APK ve Windows klasörünü kullanın.
- Geçici QA-Polish profilinin temizliği: cihazın test dışı ekran değişimleri nedeniyle kullanıcı yanıtı bekleniyor.

## Önceki 0.2.0 teslim kaydı (11 Kasım)

Final delivery SHA256: APK E26DA2A912C94054CB48B416D221D84A092FCB58D75166C8436B9BEE93D092C3; host DLL 0E042FEDF7922BB63BE9D2D4456A350C43FCC1EB1949BB16C45B2CDE563DD006. Installed version3/0.3.0 confirmed; current-PID crash buffer empty. Device interaction paused after unexpected screen changes, pending user response; QA-Polish profile cleanup remains.

Follow-up: user released the phone. Deleted only QA-Polish; profile list now1/20 with Masaüstü active and last-profile deletion disabled. Returned dashboard, USB connected and CPU/GPU/RAM live. Evidence final-profiles-cleaned.png/xml and final-dashboard.png/xml. Temporary-profile cleanup is complete.
