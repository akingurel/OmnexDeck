# Omnex Deck — güncel durum (20 Aralık 2026)

## 20 Aralık 2026 — 0.8.1 arama, Sıradaki ve sıcaklık düzeltmesi
- Spotify: `/v2/spotify/search` (10 şarkı, 3 sanatçı, 5 albüm), `/v2/spotify/queue` (GET, en çok 20; POST sıraya ekler). Telefonda büyüteç ve Sıradaki düğmeleri, şarkı satırlarında sıraya ekleme. Klavye sonrası sistem çubukları yeniden gizlenir.
- Sıcaklık hatası: gösterge `Gpu*` sıcaklıklarının en yükseğini (hot spot) gösteriyordu. Ölçüm: nvidia-smi 42,5 / GPU Core 42 / Hot Spot 50,4 °C. Ana değer artık GPU Core (`PrimaryTemperature` ve telefonda `SensorMath.primaryTemperature`, aynı kural); çekirdek sensörü yoksa hot spot yerine "okunamıyor". Hot spot ayrıntıda kendi adıyla yazılır. Geçmiş grafiği ve Studio da aynı kuralı kullanır.
- CPU: `Core (Tctl/Tdie)` korunuyor (ölçüm 72–74 °C, CCD1 70–71 °C). MSI Center'ın CPU değeriyle aynı çıktı (70/70 °C); değiştirmeye gerek yok.
- Fiziksel kablo çıkar/tak kullanıcıyla yapıldı, ancak Omnex o sırada kapalıydı; açılınca tünel ~2 sn'de kuruldu. Omnex açıkken çıkar/tak hâlâ denenmedi.
- Doğrulama: Studio 65/65, entegrasyon 32/32, Android birim/lint başarılı. Venus E3'te 0.8.1 kurulu: GPU 51° (sürücü 51,1), arama sonuçları ve boş Sıradaki ekranı görüldü (`outputs/qa-temp-*.png`, `qa-sp8-*.png`).
- Windows 0.8.1 ana EXE'ye yayınlandı; telefon Omnex açılınca kendiliğinden bağlandı. MSI Center ile yan yana: CPU 70/70 °C, GPU MSI 54, Studio 54-55, telefon 55, sürücü 55,1 °C.
- Kullanıcı arama sonucundan çaldı; oynatıcı ve listedeki çalan satır doğru göründü. Test edilmedi: sıraya ekleme ve dolu Sıradaki listesi.
- İki satırlık şarkı adında kalbin altının kesilmesi düzeltildi (telefona kuruldu). Studio'daki sabit "0.4.1" etiketi derleme sürümünü okuyacak şekilde değişti: derlendi, ana EXE'ye henüz yayınlanmadı.
- `--sensor-probe` dosya değil KLASÖR adı ister ve UAC açar.

## 18 Aralık 2026 — 0.7.0 Spotify uygulama sayfası (Astra 6.3 incelemesiyle)
- Kullanıcı Spotify panelini sıkışık ve erişimi zor buldu; Astra 6.3'e (`gpt-6.3-astra`, Codex CLI, salt okunur) inceletmek istedi. Anlatım: `docs/spotify-page-design.md`.
- Android: `AppPage`/`AppPages` ortak altyapısı (Dialog değil; deck ile aynı pencerede tam ekran, immersive). `SpotifyPage.kt` (`SpotifySheet.kt` kaldırıldı): solda sabit oynatıcı (104 dp kapak, kalp, ilerleme yerel akış, karıştır/önceki/56 dp oynat/sonraki/tekrar simgeleri), sağda Listeler · Beğenilenler · Geçmiş · En çok sekmeleri, satırları yeniden kullanan `ListView`, iskelet/boş/hata/izin durumları, 100 şarkı notu, uzun başlığı kelime bölmeden küçültme. Spotify tuşu (katalogdaki `panel: "spotify"`) sayfayı açar, Spotify kapalıysa önce başlatır; sayfası olan tuşta köşe rozeti. Alt çubuktaki nota düğmesi kaldırıldı; Ses ve medya penceresinde "Spotify'ı aç". Geri tuşu: açık liste → ana ekran. Sayfa açıkken otomatik sayfa geçişi beklemede.
- Host: yeni izinler (`user-library-read/modify`, `user-top-read`) ve alınan izinlerin saklanması; `/v2/spotify/liked` (`GET /me/tracks`, 150'ye kadar), `/v2/spotify/top` (`/me/top/tracks`, son 4 hafta), `POST /v2/spotify/like` (2026 `PUT/DELETE /me/library?uris=`), `POST /v2/spotify/launch` (katalog kaydı ya da `spotify:`), oynatıcıda `liked` (şarkı başına bir kez `GET /me/library/contains`). `/v2/status`: `spotifyScopes`, `spotifyRunning`; `/v2/catalog`: `panel`. Yalnız `HttpContext` alan launch ucu RequestDelegate'e bağlanıp yanıtı yutuyordu, `Delegate` ile düzeltildi.
- Doğrulama: Studio 62/62, HTTPS entegrasyonu 32/32, Android birim/lint (0 hata) başarılı. Gerçek Venus E3'te: tuş rozeti, tuştan tam ekran sayfa, çalan şarkı + kapak + ilerleme + dolu kalp (beğenilmiş), dört sekme tek satırda, Listeler kapaklı, Beğenilenler doluyor ve çalan şarkı işaretli (`outputs/qa-sp7-1…4.png`). Kullanıcı yeni izinler için Studio'dan yeniden bağlandı.
- Test edilmedi: kalple beğeni ekle/kaldır komutu, En çok ve Geçmiş sekmesinin cihazda görünümü, Spotify kapalıyken tuşla başlatma.
- Kullanıcı bildirdi: "işlevini yapsa bile hata çıkıyor", karıştırma sorunlu. Kök neden (`%TEMP%\OmnexDeck-spotify.log`): Spotify kontrol uçları başarıda 200 + düz metin gövde dönüyor; `Send` her gövdeyi JSON sanıp `JsonReaderException` → 502. Düzeltme: komutlarda gövde okunmuyor (`readBody:false`), veri uçlarında yalnız `{`/`[` ile başlayan gövde ayrıştırılıyor; regresyon testi eklendi (Studio 63/63); gerçek hesapta shuffle/repeat (durum değiştirmeyen değerlerle) başarılı.
- Telefon: karıştırma/tekrar dokunuşta hemen gösteriliyor, Spotify onaylayana kadar (≤6 sn) eski sorgu geri çevirmiyor, başarısızlıkta geri alınıyor (Spotify yeni durumu ~2 sn gecikmeyle bildiriyor). Düzeltilmiş EXE yayınlandı; kullanıcı müzik çalarken telefonda denedi ve karıştırmanın artık düzgün çalıştığını bildirdi (18 Aralık). Liste kapakları bir kez boş kaldı, yeniden üretilemedi; kapak isteği hata verirse 3 sn sonra bir kez yeniden deneniyor ve `OmnexSpotify` etiketiyle logcat'e yazılıyor. Arama ve "Sıradaki" ikinci turda. Spotify'ın algoritmik listeleri (Günlük karışım vb.) API'ye kapalı.

## 18 Aralık 2026 — 0.6.0 Spotify paneli (ilk dilim)
- Kullanıcı Premium olduğunu söyledi; Spotify Web API ve giriş için 127.0.0.1:47835 geçici dinleyicisine onay verdi (AGENTS.md'ye kaydedildi).
- Host: `SpotifyCore.cs` (PKCE, DPAPI token deposu, döner refresh token, 401→yenile→tekrar, 429 Retry-After, `/me/playlists`, `/playlists/{id}/items` [2026 şekli: `item`], son çalınanlar, `/me/player`, bilgisayar cihazını hedefleyen çalma, kontrol komutları, yalnız Spotify CDN'inden ve host anahtarıyla kapak), `SpotifyLogin.cs` (tek seferlik Kestrel dinleyicisi). Uçlar: `/v2/spotify/player|playlists|playlist/{id}|recent|image/{key}` ve replay korumalı `POST /v2/spotify/play`, `/v2/spotify/control/{next|previous|pause|resume|shuffle|repeat|seek}`. `/v2/status` → `spotify: bool`.
- Studio: Ses ve medya altında SPOTIFY kartı (Client ID, bağlan, bağlantıyı kes).
- Android 0.6.0 (7): alt barda yalnız Spotify bağlıyken görünen müzik düğmesi → `SpotifySheet` (kapak, ilerleme/konum, önceki/oynat/sonraki, karıştır, tekrar; Listeler/Son çalınanlar; listeye dokun → şarkılar → dokunarak liste içinden çal, Tümünü çal). Panel açıkken oynatıcı 4 sn'de bir sorgulanır.
- Doğrulama: Studio 57/57 (9 Spotify testi, sahte HTTP), Core 11/11, HTTPS entegrasyonu 32/32, Android derleme/lint/birim testleri başarılı; yalıtılmış hostta Spotify uçları: kimliksiz 401, bağlı değil 409 + açık mesaj, istek kimliksiz POST 409, bilinmeyen görsel 404. APK 0.6.0 Venus E3'e kuruldu.
- Gerçek hesap (18 Aralık): kullanıcı Studio'dan bağlandı (`spotify.bin` oluştu, 47835 kapandı). Telefonda müzik düğmesi göründü, panel açıldı; listeler ilk denemede 500 verdi: Spotify `images[].width` için `null` gönderiyor, `TryGetInt32` null'da hata fırlatıyordu. Sayı okuyucular düzeltildi, beklenmeyen yanıtlar artık 502 + `%TEMP%\OmnexDeck-spotify.log`. Listeler sayfalı okunuyor (en fazla 200). Düzeltilmiş kodla gerçek hesapta salt okunur kontrol: 133 liste, 100 şarkılık liste içeriği, son çalınanlar, kapak indirme çalıştı; oynatıcı (Spotify kapalıyken) boş.
- Ana EXE henüz bu düzeltmeleri içermiyor (yayın için Omnex'in kapanması gerekiyor). APK alt bar düzeltmesiyle yeniden kuruldu. Studio 59/59.
- Düzeltmeler ana EXE'ye yayınlandı (yayın betiği kilitli EXE için 15 sn yeniden dener). Gerçek telefonda: 133 liste kapaklarıyla, liste içeriği açıldı; kullanıcı panelden çaldı, oynatıcı "Kam – Pentagram", cihaz adı, kapak, duraklat simgesi ve ilerleyen konum (0:00 → 0:19) doğru göründü (`outputs/qa-spotify-5.png`, `qa-spotify-r4.png`).
- Bulunan kusurlar ve düzeltmeleri: kapak istekleri liste/şarkı isteklerinin önünü tıkıyordu → kapaklar ayrı 2 iş parçacıklı kuyrukta; şarkı değişince "şu an çalıyor" vurgusu güncellenmiyordu → listede yenileniyor. Bu APK derlendi (birim/lint başarılı) ama kullanıcı telefonu kullanırken kurulmadı.
- Test edilmedi: ileri/geri, karıştır/tekrar ve konum sürükleme komutlarının ayrı ayrı sonucu; panel diğer pencereler gibi sistem çubuklarını gösteriyor (tam ekran değil). Arama ikinci dilimde. Liste içeriği ilk 100 şarkıyla sınırlı.
- Yedek: `outputs/backup-before-spotify`.

## 18 Aralık 2026 — 0.5.0 uygulamaya göre otomatik sayfa
- Studio'da sayfa listesinin altında **Otomatik geçiş…**: açık pencerelerden (veya adıyla, ör. `code.exe`) en fazla 8 uygulama bir sayfaya bağlanır. Bir uygulama aynı profilde tek sayfaya bağlanabilir; seçilince eski sayfadan taşınır. Sayfa çoğaltılınca eşleştirme kopyalanmaz.
- Şema: `PageDefinition.AutoApps` (küçük harfli program adları). Eski belgeler boş listeyle yüklenir. `/v2/status` artık `autoPages` (öndeki uygulamaya bağlı sayfa kimlikleri, profil başına en fazla bir) döndürür; uygulama adı telefona gönderilmez.
- Host: `ForegroundApp` (GetForegroundWindow + QueryFullProcessImageName, salt okuma), `ForegroundTracker`. Görev çubuğu/Başlat/arama/kilit ekranı/Omnex odakları sayfayı değiştirmez; ancak son uygulama kapandıysa masaüstü odağı sayfayı serbest bırakır.
- Telefon kaydı `RemoteEditPolicy.KeepHostOnly` ile eşleştirmeyi korur ve yenisini ekleyemez (eski APK dahil).
- Android 0.5.0 (6): `AutoPageState` geçişi yalnız değişimde yapar; eşleşmeyen uygulamaya geçince otomatik geçişten önceki sayfaya döner; elle sayfa seçimi bir sonraki değişime kadar korunur; düzenleme modu veya açık pencere varken beklenir. Gecikme en fazla ~2 sn (durum sorgu aralığı).
- Doğrulama: Studio 48/48, Core 11/11, Actions 30/30, HTTPS entegrasyonu 32/32, Android birim 20/20, assembleDebug + lintDebug başarılı. APK Venus E3'e kuruldu (versionCode 6). Yalıtılmış host örneğinde (port 47832) gerçek Not Defteri ile: önde değilken `[]`, öndeyken `[notes]`, kapanınca `[]`; `autoApps` içermeyen telefon kaydından sonra eşleştirme korundu.
- Test edilmedi: kullanıcının kendi profilinde gerçek telefonda görsel geçiş (kullanıcı eşleştirmesi henüz yok).

## 18 Aralık 2026 — otomatik USB yeniden bağlanma
- Studio 3 saniyede bir `adb devices` ve `adb reverse --list` ile bakar; hedef telefon görünür ama 47831 tüneli yoksa `reverse`'ü kendisi kurar. Kablo çıkıp takılınca veya ADB sunucusu yeniden başlayınca elle "Yenile ve bağla" gerekmez.
- Hedef seçimi (`UsbAutoPolicy`): elle bağlanan son telefonun serisi `%LOCALAPPDATA%\OmnexDeck\usb.json` içinde (yalnız seri, sır değil). Kayıtlı telefon yoksa başka telefona geçilmez; kayıt yoksa yalnız tek bir Venus E3 seçilir. Tanınmayan telefon bir kez elle bağlanmalıdır.
- Kod: `src/Omnex.Host/UsbAutoConnect.cs`, `UsbBridge.IsReversed`, `StudioForm.WatchUsb/AutoUsbTick`. Elle bağlama ile izleyici aynı kilidi paylaşır.
- `scripts/Publish-Windows.ps1` Windows PowerShell 5.1 ile uyumlu hale getirildi (`File.Replace`); pwsh bu bilgisayarda kurulu değil. Yayın sırasında çalışan ADB sunucusu `platform-tools/adb.exe`'yi kilitler: önce `adb kill-server`.
- Doğrulama: Studio 41/41 (3 yeni USB testi), Core 11/11, Actions 30/30, host derleme 0 hata/0 uyarı. Gerçek Venus E3'te `adb reverse --remove tcp:47831` sonrası tünel ~3 sn içinde kendiliğinden döndü; `adb kill-server` sonrası tünel yerindeydi. Telefonda canlı CPU/GPU/RAM ve sıcaklıklar görüldü: `outputs/qa-autoreconnect.png`.
- Test edilmedi: fiziksel kablo çıkar/tak (tünel silme ile benzetildi).

## 27 Kasım 2026 — sabit Windows EXE konumu
- Kullanıcının açacağı güncel uygulama artık proje ana dizinindeki `OmnexDeck.exe`; .NET 10 self-contained tek dosyalı yayın. USB bağımlılıkları ana dizindeki `platform-tools` klasöründe.
- Sonraki Windows teslimlerinde `scripts/Publish-Windows.ps1` çalıştırın. Başarılı yayından sonra ana EXE güncellenir. README ve AGENTS.md bu teslim kuralını içerir.
- Derleme başarılı; eski `dist/windows` süreci kapatıldı, ana dizindeki EXE başlatıldı ve `Omnex Deck Studio` penceresi listelendi. Sensör okuyucusunun otomatik UAC akışı nedeniyle bu tur canlı sensör sonucu ayrıca doğrulanmadı.
- Klasör halen Git deposu değil; uzak depo güncellemesi çekildiği iddia edilmemeli.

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
- Geçici QA-Polish profili kullanıcı telefonu bıraktıktan sonra silindi; yalnız Masaüstü kaldı ve etkin. Son profil silme düğmesi pasif. Telefon canlı USB ve CPU/GPU/RAM değerleriyle ana ekranda bırakıldı (outputs/qa-polish/final-dashboard.png).

## Önceki 0.2.0 teslim kaydı (11 Kasım)

## Teslim edilen sürüm
- Windows host ve Android 0.2.0 (versionCode 2) güncellendi; gerçek Venus E3'e kuruldu. Telefon Masaüstü profilinde ve canlı USB bağlantısında bırakıldı.
- Kullanıcının seçtiği C yerleşimi + A renkleri: lacivert/mavi/mercan/mint, üstte CPU/GPU/RAM, RAM yanında doğrudan temizleme yapan süpürge, solda dört kısayol, sağda daire/yay motifli oynatma tuşu ve üç ses tuşu.
- İlk uygulama görüntüsü kullanıcı tarafından referansa benzemediği için reddedildi. Gerçek kartlar, logo, büyük simgeler, iki satırlı etiketler ve alt bar Canvas ile yeniden çizildi. Referans yerine gerçek cihaz görüntüsüyle kontrol edildi.
- Son gerçek ekran: `outputs/qa-redesign/delivered.png`. RAM sonucu: `outputs/qa-redesign/ram-result.png`.

## Özelleştirme
- Telefonda Düzenle veya uzun basma: sekiz tuşun eylemi, adı, vektör simgesi ve rengi değişir. Atanmamış kısayola dokunmak düzenleyiciyi açar.
- Tarayıcı/Kod/Müzik/Ekran görüntüsü görsel önayarlardır; henüz uygulama atanmadı. Bunlar kurulu uygulama/ekran yakalama entegrasyonu vaat etmez.
- Windows'ta **Telefon kısayollarını düzenle** ile dört EXE yuvası seçilir veya temizlenir. Yeni ayarlarda Not Defteri/Hesap Makinesi varsayılanı yoktur; mevcut kayıtlı seçimler korunur.
- 20 adede kadar yerel profil oluşturma/seçme/yeniden adlandırma/silme; tuş adları 22, profil adları 24 karakter. EXE atamaları host üzerinde ortak, profiller telefonda yereldir. Her profil tek sayfalı sekiz tuş düzenidir.

## RAM temizleme
- Kullanıcı eksik temizleme işlevini ve üst bardaki süpürgeyi açıkça istedi; ikisi de uygulandı.
- Süpürge doğrudan `memoryClean` eylemini çalıştırır; RAM değeri canlı bellek ayrıntılarını açar. Sonuç ekranında ölçülen toplam kullanım önce/sonra ve işlenen/atlanan süreç sayısı gösterilir.
- EmptyWorkingSet yalnız host ile aynı SID ve aynı pozitif oturumdaki süreçler için; host kendisi hariç. Süreç kapatma, sürücü, servis, standby-cache veya pagefile değişikliği yok.
- 8 saniyelik tarama bütçesi süreçler arasında denetlenir; tek native çağrı zorla kesilmez. Eşzamanlı istek reddedilir; bitişten sonra 30 saniye bekleme vardır. Android yalnız bu komutta 60 saniye yanıt bekler.
- İlk cihaz denemesinde 15 saniyelik yanıt süresi sonuç ekranını kaçırabildi; süre bütçesi ve istemci bekleme süresi düzeltildi. Son denemede sonuç ekranı **20,09 GB -> 18,68 GB, anlık 1,40 GB daha az; 434 işlenen / 166 atlanan** gösterdi. Bunlar test anı ölçümleridir, kalıcı azalma veya hız artışı garantisi değildir.

## Doğrulama
- Core 10/10; Actions/bellek politikası 30/30; teslim EXE'sinde gerçek pinli HTTPS entegrasyonu 16/16.
- Android profil normalizasyonu 3/3; assembleDebug ve lintDebug başarılı, 0 hata / 33 uyarı.
- Gerçek Venus E3 (seri <telefon-seri-no>), Android 7, 720x1280; etkin yoğunluk 360, yaklaşık 568x320dp yatay alan.
- QA profili oluşturma, uzun özel ses tuşu adını kaydetme, uygulamayı yeniden açınca profil/adın kalması ve etiketin kırpılmaması doğrulandı. Geçici QA profili silindi, Masaüstü geri seçildi.
- Açık RAM ayrıntısı sırasında USB reverse 12 saniye kaldırıldı: eski değerler temizlendi, temizleme düğmesi devre dışı oldu. Tünel geri kuruldu, canlı değerler döndü. Son uygulama PID'sinin crash buffer'ı boştu.
- Bağımsız incelemede bulunan eski diyalog değerleri, kuyruktaki komutun pause sonrası çalışması ve uzun RAM işi sırasında eski verinin kalması düzeltildi. UI zamanlayıcısı iş kuyruğundan bağımsız 10 saniyelik tazelik sınırını uygular.

## Paketler ve çalışma
- Proje kökü: `C:\Users\USER\Desktop\projeler\OmnexDeck`.
- APK: `outputs/OmnexDeck-Android7.apk`; Windows: `outputs/OmnexDeck-Windows/OmnexDeck.exe`.
- Önceki teslim yedeği: `outputs/backup-before-redesign`.
- CPU sıcaklığı bu bilgisayarda PawnIO 2.2.0 + yönetici host gerektirir. `OmnexDeck-Yonetici.cmd` ile açılır; ana hostun açtığı uygulamalar da bu yetkiyi devralır.
- USB-only: 127.0.0.1:47831, ADB reverse, TLS pinning, mevcut eşleştirme korundu. Sırlar `%LOCALAPPDATA%/OmnexDeck` ve Android özel alanında; kaynaklara alınmadı.
- Android derleme bu oturumda JDK `C:/Users/USER/.jdks/jdk-21.0.12.1+1`, SDK `C:/Users/USER/AppData/Local/Android/Sdk`, eski çalışma önbelleği `C:/Users/USER/Documents/Codex/2026-11-10/omnex-x20/work/gradle-home` ile yapıldı. Yeni ortamda normal bağımlılık indirmesi gerekebilir.

## Açık işler
- Yönetici sensör okuyucusunu ana kontrol sunucusundan ayırmak.
- Gerçek ses çıkışı/oynatıcı davranışı ve seçilen EXE'nin GUI üzerinden uçtan uca kabulü; bu oturum kullanıcı uygulamalarını açmadı veya medya tuşlarını çalıştırmadı.
- Fiziksel kablo tak/çıkar, uzun pil testi, release imzalama.
- İçe aktarılan özel ikonlar, sürükleyerek boyutlandırma, OBS/makrolar ve mikrofon kontrolü yok.
- `docs/validation.md` tarihli kanıttır; yeni sohbette cihaz/süreç durumunu tekrar doğrulayın. AkinOS bu görevde etkinleştirilmedi.


