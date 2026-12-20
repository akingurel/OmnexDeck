# Omnex Deck — proje devam bilgisi

Yeni sohbette önce `PROJECT-STATUS.md`, sonra `README.md` okuyun. Kullanıcıyla Türkçe konuşun.

## Sabit kararlar
- Windows C#/.NET 10 EXE + Android 7 (minSdk 24) Kotlin native APK.
- Kullanıcı açıkça USB istedi. Wi-Fi/LAN dinleyicisi eklemeyin; Windows yalnızca `127.0.0.1:47831` dinler, seçilen fiziksel telefon ADB reverse ile bağlanır.
- Kullanıcı onaylı istisna (18 Aralık 2026): Spotify girişi sırasında yalnız `http://127.0.0.1:47835/callback` tek seferlik açılır (state kontrolü, en fazla 3 dk). Bilgisayar Spotify Web API'ye internetten bağlanır; telefon yine yalnız USB kullanır, Spotify token'ı DPAPI ile `%LOCALAPPDATA%\OmnexDeck\spotify.bin` içinde kalır ve telefona gitmez.
- Root veya tarayıcı arayüzü gerekmez. Şifreli bağlantı ve sertifika sabitlemesini koruyun.
- Okunamayan veya eski sıcaklık değerlerini gerçek 0 °C gibi göstermeyin.
- CPU sıcaklığı bu bilgisayarda PawnIO 2.2.0 ve yönetici erişimi gerektiriyor. Kurulum kullanıcı onayıyla tamamlandı ve gerçek telefonda doğrulandı.
- Uygulamanın tamamı şu an yönetici olarak çalıştırıldığı için uygulama açma butonları da bu yetkiyi devralır. İleride yetkili sensör okuyucusunu ayrı süreç yapmak değerlendirilmelidir.

## Yerleşim
- `src/Omnex.Host`: Windows host, sensörler, USB köprüsü, komutlar, HTTPS API.
- `src/Omnex.Core`: eşleştirme, değer temizleme ve tekrar komut koruması.
- `android`: Gradle/Kotlin Android uygulaması.
- `tests`: davranış ve gerçek HTTPS entegrasyon kontrolleri.
- `outputs/OmnexDeck-Windows`: kullanıcıya teslim edilen kendinden çalışma zamanlı EXE ve ADB.
- `outputs/OmnexDeck-Android7.apk`: gerçek Venus E3'e kurulan geliştirme APK'sı.

## Devam ederken
- Windows teslimini `scripts/Publish-Windows.ps1` ile yapın. Kullanıcının açacağı güncel tek dosyalı EXE her zaman proje ana dizinindeki `OmnexDeck.exe` olmalı; yalnız outputs altında bırakmayın. USB araçları ana dizindeki `platform-tools` klasöründe bulunur.
- `docs/validation.md` tarihli kanıttır; mevcut süreç/cihaz/dosya durumunu tekrar doğrulayın.
- Telefon adı Venus E3; başka bağlı telefonlara otomatik kurulum yapmayın. ADB seri numarasını güncel listeyle doğrulayın.
- Sırlar `%LOCALAPPDATA%\OmnexDeck` ve Android'in özel uygulama alanındadır; kaynak arşivine veya Git'e eklemeyin.
- AkinOS yalnızca kullanıcının genel talimatındaki açık aktivasyon koşullarıyla yüklenir. Bu dosya vault protokolünü kendiliğinden etkinleştirmez.
