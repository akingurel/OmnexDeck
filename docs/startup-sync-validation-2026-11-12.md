# Otomatik sensör başlangıcı ve tuş senkronu — 12 Kasım 2026

- Teşhis: Windows Studio 0.4.0 çalışırken Venus E3 üzerinde 0.3.0 (versionCode 3), MainActivity açıktı. Eski telefon sürümü Studio v2 profil senkronunu desteklemiyordu.
- Android 0.4.0 (4) assembleDebug ve 11 birim testi başarılı. Venus E3 <telefon-seri-no> üzerinde install -r başarılı; uygulama verileri silinmedi.
- Telefonun profil önbelleği ile Windows workspace.json içindeki tuş eylemleri salt okunur karşılaştırıldı: önce revizyon 1, sonra kullanıcının yeni değişiklikleriyle revizyon 4; her iki cihaz 8 tuş, 0 eylem farkı. Son karşılaştırma outputs/qa-startup-sync/sync-comparison-latest.json.
- Gerçek telefon ekranı outputs/qa-startup-sync/phone-synced.png: Spotify etiketi, USB ve CPU sıcaklığı görünür.
- StudioForm.OnShown artık yalnız ayrı salt okunur sensör işçisini otomatik başlatır. Ana Studio normal yetkide kalır. Uygulama içi ek onay atlanır; Windows UAC onayı korunur. İptalde hata gösterilir, tekrarlayan UAC döngüsü yok; Sistem'deki manuel düğme yeniden denemeye izin verir.
- Windows Release self-contained publish başarılı; NuGet güvenlik verisi kaynağına erişim için NU1900 uyarısı vardı. Studio davranış testleri 31/31 geçti.
- Yeni Windows dosyaları outputs/OmnexDeck-Windows'a kopyalandı. Canlı otomatik başlangıç kabulü için kullanıcı düzenlemesini bitirdikten sonra yeniden başlatma bekleniyor.
