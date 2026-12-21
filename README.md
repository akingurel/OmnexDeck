<h1 align="center">Omnex Deck</h1>

<p align="center">
  Eski Android telefonunu USB ile bilgisayarına bağla.<br>
  Sık kullandığın kısayolları klavyenin yanına taşı.
</p>

<p align="center">
  <a href="https://github.com/akingurel/OmnexDeck/releases/download/v0.8.1/OmnexDeck-Setup-0.8.1-win-x64.exe"><img alt="Windows x64 kurulum dosyasını indir" src="https://img.shields.io/badge/Windows_x64-Setup_indir-1454EF?style=for-the-badge&amp;labelColor=101B38"></a>
  <a href="https://github.com/akingurel/OmnexDeck/releases/download/v0.8.1/OmnexDeck-0.8.1.apk"><img alt="Android 7 ve üzeri için APK indir" src="https://img.shields.io/badge/Android_7%2B-APK_indir-107861?style=for-the-badge&amp;logo=android&amp;logoColor=56E6BE&amp;labelColor=101B38"></a>
</p>

<p align="center">
  <a href="https://github.com/akingurel/OmnexDeck/releases/tag/v0.8.1">0.8.1 ön sürümü</a> · <a href="#ilk-kurulum">İlk kurulum</a> · <a href="#spotify">Spotify</a>
</p>

<p align="center">
  <img src="docs/images/telefon.png" alt="Venus E3 ekranında uygulama kısayolları, oynatma ve ses tuşları ile canlı sistem göstergeleri" width="860">
  <br><sub>Vestel Venus E3 · Android 7</sub>
</p>

Oyundan çıkmadan şarkıyı değiştir, toplantıda mikrofonu kapat ya da kulaklıktan hoparlöre geç. Bilgisayarda yaptığın işe devam ederken telefonun üst satırından işlemci ve ekran kartı sıcaklıklarını da görebilirsin.

## Masana göre düzenle

Windows'ta **Omnex Deck Studio**'yu açıp telefonda görmek istediğin tuşları yerleştir. Örneğin oynat tuşunu iki satıra yayabilir, ses tuşlarını hemen altına dizebilirsin. Renkleri, simgeleri ve tuş adlarını da buradan değiştirirsin.

<p align="center">
  <img src="docs/images/studio.png" alt="Studio düzenleyicisinde telefon önizlemesi, profil listesi ve tuş ayarları" width="860">
</p>

Bir tuşla proje klasörünü, editörünü ve tarayıcıdaki dokümanı sırayla açabilirsin. Her uygulamada farklı kısayollar kullanıyorsan ayrı sayfalar oluştur. Bilgisayarda pencere değiştirdiğinde telefon da o uygulamaya ayırdığın sayfaya geçer.

## İlk kurulum

1. Bilgisayarına [Windows kurulum dosyasını](https://github.com/akingurel/OmnexDeck/releases/download/v0.8.1/OmnexDeck-Setup-0.8.1-win-x64.exe), telefonuna [Android APK'sını](https://github.com/akingurel/OmnexDeck/releases/download/v0.8.1/OmnexDeck-0.8.1.apk) indirip kur. Windows paketi .NET çalışma zamanını ve USB araçlarını içerir.
2. Telefonda **Geliştirici seçenekleri → USB hata ayıklama** ayarını aç. Veri aktarabilen bir USB kablosu kullan ve telefonda kendi bilgisayarına izin ver.
3. İki uygulamayı da aç. Studio'da **Bağlantı** bölümünden telefonunu seç ve **Yenile ve bağla** düğmesine bas.
4. **Kodu aç** düğmesiyle aldığın altı haneli kodu telefona gir. İki ekrandaki sertifika kimlikleri eşleşiyorsa bağlantıyı onayla.

Sonraki sefer Studio açıkken kabloyu takman yeterli. Telefon bilgisayarla yalnızca USB üzerinden haberleşir. Root veya Wi-Fi gerekmez.

<details>
<summary>İşlemci sıcaklığı görünmüyorsa</summary>

Bazı bilgisayarlarda sensör okuyucusu yönetici izni ve [PawnIO](https://pawnio.eu/) sürücüsü gerektirir. Sıcaklık okunamasa da diğer tuşları kullanabilirsin. Ekran kartı için ana ekranda çekirdek sıcaklığı, ayrıntılarda ise varsa en sıcak nokta (hot spot) gösterilir.

</details>

## Spotify

Telefondan şarkı arayabilir, sıraya parça ekleyebilir ve çalma listelerine göz atabilirsin. Spotify bağlantısı isteğe bağlıdır ve Premium hesap gerektirir.

1. [Spotify Developer Dashboard](https://developer.spotify.com/dashboard) üzerinden bir uygulama oluşturup **Web API** seçeneğini işaretle.
2. Redirect URI alanına `http://127.0.0.1:47835/callback` ekle.
3. Client ID'yi Studio'da **Ses ve medya → Spotify** alanına yapıştırıp hesabına giriş yap.

Spotify'a bilgisayarın bağlanır. Erişim anahtarı Windows'ta şifreli saklanır ve telefona gönderilmez.

<details>
<summary>Kaynak koddan derleme ve testler</summary>

Windows için .NET 10 SDK ve Android SDK Platform-Tools, Android için JDK 21 ve Android SDK 35 gerekir. `JAVA_HOME` ve `ANDROID_HOME` değişkenlerini ayarla. Windows uygulamasını güncellemeden önce sistem tepsisindeki **Çıkış** seçeneğiyle kapat.

```powershell
./scripts/Publish-Windows.ps1
dotnet run --project tests/Omnex.Core.Tests
dotnet run --project tests/Omnex.Actions.Tests
dotnet run --project tests/Omnex.Studio.Tests
dotnet build src/Omnex.Host
dotnet build tests/Omnex.Integration
./tests/run-integration.ps1

cd android
./gradlew.bat assembleDebug testDebugUnitTest lintDebug
```

Windows kurulum paketini oluşturmak için yayından sonra [Inno Setup](https://jrsoftware.org/isinfo.php) ile `scripts/OmnexDeck.iss` dosyasını derle. Android geliştirme APK'sı ile GitHub'daki yayın APK'sı farklı anahtarlarla imzalanır. Biri diğerinin üzerine kurulamaz.

[API](docs/studio-api.md) · [Teknik notlar](docs/teknik-notlar.md)

</details>

## Lisans

Omnex Deck [MIT Lisansı](LICENSE) ile yayımlanır. [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [.NET](https://github.com/dotnet), [Kotlin](https://github.com/JetBrains/kotlin) ve Android Platform-Tools kendi lisanslarına tabidir. Omnex Deck'in Spotify ile resmî bir bağı yoktur.
