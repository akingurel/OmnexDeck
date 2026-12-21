<h1 align="center">Omnex Deck</h1>

<p align="center">
  Eski Android telefonunu USB kablosuyla bilgisayarının kontrol paneline çevirir.<br>
  Uygulama aç, müziği yönet, sıcaklıkları izle. Hepsi tek dokunuşla.
</p>

<p align="center">
  <img alt="Sürüm 0.8.1" src="https://img.shields.io/badge/s%C3%BCr%C3%BCm-0.8.1-0D4AFF">
  <img alt="Windows, .NET 10" src="https://img.shields.io/badge/Windows-.NET%2010-0B1B40">
  <img alt="Android 7 ve üzeri" src="https://img.shields.io/badge/Android-7%2B-2BB58A">
  <img alt="Bağlantı: yalnız USB" src="https://img.shields.io/badge/ba%C4%9Flant%C4%B1-yaln%C4%B1z%20USB-FF5458">
</p>

<p align="center">
  <img src="docs/images/telefon.png" alt="Telefondaki Omnex Deck: üstte CPU, GPU ve RAM göstergeleri, altında uygulama ve ses tuşları" width="820">
</p>

Omnex Deck iki parçadan oluşur: bilgisayarda çalışan **Windows Studio** ve telefondaki **Android uygulaması**. Tuşları Studio'da düzenlersin, telefonda kullanırsın. Telefonun root'lu olması ya da aynı Wi-Fi ağında bulunması gerekmez.

## Neler yapar?

- **Tuşlar.** Uygulama, klasör ve web adresi açar; klavye kısayolu gönderir, ekran görüntüsü alır. Birkaç eylemi tek tuşta sıralayabilirsin.
- **Profil ve sayfalar.** Her sayfada 6×3 hücrelik bir ızgara var; tuşların yerini, boyutunu, rengini ve simgesini sen seçersin.
- **Uygulamaya göre sayfa.** Bilgisayarda öne gelen uygulamaya göre telefondaki sayfa kendiliğinden değişir.
- **Spotify.** Listelerin, beğendiklerin, geçmişin ve en çok dinlediklerin telefonda. Şarkı arayabilir, sıraya ekleyebilir, çalanı yönetebilirsin.
- **Sistem takibi.** CPU, GPU ve RAM kullanımı ile sıcaklıklar canlı görünür. Okunamayan bir değer 0 °C gibi gösterilmez.
- **Ses.** Ses düzeyi, çıkış aygıtı, mikrofon ve medya tuşları elinin altında.
- **Otomatik bağlantı.** Bir kez tanıttığın telefonu kabloya taktığında bağlantı yeniden kurulur.

<p align="center">
  <img src="docs/images/studio.png" alt="Windows Studio: solda profil ve sayfalar, ortada telefon önizlemesi" width="820">
  <br><sub>Windows Studio: profiller, sayfalar ve telefonun canlı önizlemesi</sub>
</p>

## Nasıl bağlanır?

```mermaid
flowchart LR
    T["Android uygulaması"] -->|"USB · ADB reverse<br>sertifikası sabitlenmiş HTTPS"| S["Windows Studio<br>127.0.0.1:47831"]
    S --> A["Uygulamalar, ses, kısayollar"]
    H["Yetkili sensör okuyucusu"] --> S
    S <-->|"İsteğe bağlı"| P["Spotify Web API"]
```

- Sunucu yalnızca `127.0.0.1` adresini dinler; yerel ağa açılmaz.
- Eşleştirme, 5 dakika geçerli 6 haneli bir kodla yapılır. Telefon bilgisayarın sertifikasını tanır ve başka bir sertifikayı kabul etmez.
- Telefon dosya yolu ya da komut gönderemez, yalnız kayıtlı tuşları çalıştırır.
- Spotify erişim anahtarı Windows'ta şifreli saklanır ve telefona gönderilmez.

## Kurulum

### Gerekenler

| Parça | Gereken |
|---|---|
| Bilgisayar | Windows ve [.NET 10 SDK](https://dotnet.microsoft.com/download) |
| Telefon | Android 7 veya üzeri, USB hata ayıklama açık |
| APK derlemek için | JDK 21 ve Android SDK 35 |
| USB bağlantısı için | Android SDK içindeki `platform-tools` |

### 1. Windows uygulamasını hazırla

```powershell
./scripts/Publish-Windows.ps1
```

Betik, proje ana dizinine `OmnexDeck.exe` dosyasını ve USB araçlarını koyar. Güncelleme yaparken önce Omnex'i tepsideki **Çıkış** seçeneğiyle kapat.

### 2. Android uygulamasını kur

`JAVA_HOME` ve `ANDROID_HOME` değişkenlerini ayarladıktan sonra:

```powershell
cd android
./gradlew.bat assembleDebug
adb install -r app/build/outputs/apk/debug/app-debug.apk
```

### 3. Eşleştir

1. `OmnexDeck.exe` dosyasını aç, telefonu USB ile tak ve telefondaki hata ayıklama iznini onayla.
2. Studio'da **Bağlantı** bölümüne gir, telefonu seçip **Yenile ve bağla**'ya bas.
3. **Kodu aç**'a bas, çıkan kodu telefona yaz.
4. İki ekrandaki sertifika kimliği aynıysa eşleştirmeyi onayla.

### Spotify'ı bağla (isteğe bağlı)

Spotify Premium gerekir.

1. [Spotify Developer Dashboard](https://developer.spotify.com/dashboard)'da bir uygulama oluştur ve **Web API**'yi seç.
2. Redirect URI olarak `http://127.0.0.1:47835/callback` ekle.
3. Client ID'yi Studio'da **Ses ve medya › Spotify** alanına yapıştırıp bağlan. Client Secret gerekmez.

## Sıcaklıklar hakkında

Ana ekrandaki GPU değeri çekirdek sıcaklığıdır; en sıcak nokta (hot spot) ayrıntılarda ayrıca yazar. CPU sıcaklığını okumak için yönetici izni ve geliştirmenin yapıldığı bilgisayarda olduğu gibi [PawnIO](https://pawnio.eu/) sürücüsü gerekebilir. İzin vermezsen panelin geri kalanı çalışmaya devam eder.

## Geliştirme

```text
src/Omnex.Core    Ortak kurallar: çalışma alanı, eşleştirme, sayfa geçişi
src/Omnex.Host    Windows Studio, HTTPS API, USB köprüsü, sensörler, Spotify
android           Kotlin ile yazılmış Android uygulaması
tests             Davranış ve gerçek HTTPS bağlantı testleri
docs              Tasarım, API ve doğrulama notları
```

```powershell
dotnet run --project tests/Omnex.Core.Tests
dotnet run --project tests/Omnex.Actions.Tests
dotnet run --project tests/Omnex.Studio.Tests

dotnet build src/Omnex.Host
dotnet build tests/Omnex.Integration
./tests/run-integration.ps1

cd android
./gradlew.bat testDebugUnitTest lintDebug
```

Daha fazlası: [güncel durum](PROJECT-STATUS.md) · [API](docs/studio-api.md) · [Spotify sayfası tasarımı](docs/spotify-page-design.md) · [teknik notlar](docs/teknik-notlar.md)

## Bilinen sınırlar

- Gerçek cihaz denemeleri tek bir telefonda yapıldı: Venus E3, Android 7.0, 720×1280.
- APK şimdilik geliştirme imzasıyla derleniyor; mağaza dağıtımına hazır değil.
- Spotify'ın "Günlük Karışım" gibi otomatik listeleri API'ye kapalı olduğu için görünmez.
- Arayüz yalnız Türkçe.

## Kullanılan projeler

[LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0), [.NET](https://github.com/dotnet) ve [Kotlin](https://github.com/JetBrains/kotlin) (Apache-2.0). Omnex Deck'in Spotify ile resmî bir bağı yoktur.

## Lisans

© 2026 akingurel. Tüm hakları saklıdır. Omnex Deck’in özgün kodu, belgeleri ve görsel varlıkları için [kullanım koşulları](LICENSE) geçerlidir. Üçüncü taraf bileşenleri kendi lisanslarına tabidir.
