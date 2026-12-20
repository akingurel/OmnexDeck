# Omnex Deck telefon tasarımı — 11 Kasım 2026

Durum: Kullanıcının “yap” onayıyla uygulandı; ilk cihaz görünümü reddedilince referansa sadakat için Canvas çizimleriyle düzeltildi. Güncel kabul kanıtı docs/validation.md içinde.

## Seçilen yön

Kullanıcı C (Frekans) yerleşimini A (Modüler) renkleriyle birleştirme önerisini seçti. Önceki grafit/kehribar, boş hücre ağırlıklı tasarım reddedildi. Üst izleme barı korunacak. Sabit Not Defteri ve Hesap Makinesi tuşları olmayacak.

Alternatifler: A farklı boyutlu modüler tuşlar; B açık porselen ve fiziksel tuş görünümü; C kısayol alanı, büyük oynatma yüzeyi ve birleşik ses şeridi. Seçim C'nin yerleşimi, A'nın lacivert/mavi/mercan renkleri; ses artırma için sınırlı mint vurgu.

## Ekran

- Android 7 native, yatay 16:9; Venus E3 üzerinde gerçek boyut kabulü gerekli.
- Üstte kompakt CPU/GPU kullanım ve sıcaklık, RAM yüzdesi, USB durumu. Eksik/eski değerler tire ile gösterilir. Sensör ayrıntıları üst bardan açılır.
- Solda dört özelleştirilebilir kısayol; sağda geniş oynat/duraklat tuşu, altında sessiz/ses azalt/ses artır şeridi.
- Altta profil seçimi, sayfa bilgisi ve görünür Düzenle girişi önerilir.
- Görseldeki Tarayıcı, Kod, Müzik, Ekran görüntüsü örnek atamalardır; kullanıcı uygulamaları veya mevcut API yetenekleri olarak kabul edilmez.
- Tuş adı, simge ve eylem düzenlenebilir olmalıdır. Ayrıntılı atamaların Windows tarafında yapılması önerilir; düzenleyici kapsamı uygulama planında netleştirilecek.
- Bilinmeyen medya/sessiz durumuna sahte etkin durum gösterilmez. Komut geri bildirimi, bağlantı durumundan ayrı tutulur. Bağlantı kesilince komutlar devre dışıdır.

## RAM eylemi

Kullanıcı 11 Kasım'da RAM temizlemenin gerçekten uygulanmasını ve süpürgenin referanstaki gibi üst barda olmasını açıkça istedi. Üst bardaki süpürge manuel temizlemeyi çalıştırır, RAM değeri canlı ayrıntıları açar. Windows EmptyWorkingSet yalnız aynı SID ve aynı kullanıcı oturumundaki süreçlere uygulanır; host ve oturum 0 hariçtir. Süreç kapatılmaz, sürücü/standby cache/pagefile ayarı değişmez. API kimlik doğrulama ve tekrar korumasını kullanır; eşzamanlı çağrı reddedilir ve bitişten itibaren 30 saniye bekleme vardır. Sonuçta gerçek toplam RAM kullanımı önce/sonra ve işlenen/atlanan süreç sayıları gösterilir; azalma garantisi verilmez.

## Uygulama sınırları ve kabul

USB-only bağlantı, loopback sunucu, TLS pinning ve izinli komut kimlikleri korunur. Telefon keyfi EXE yolu/komut satırı göndermez. Özelleştirme, profil ve yeni eylemler mevcut özellikler değildir; host/API değişiklikleri gerektirebilir.

Kabul: gerçek telefon boyutunda okunabilirlik ve en az 48dp dokunma hedefleri; uzun Türkçe etiketler; kopuk bağlantı ve eksik sensör durumları; komutların doğru eşleşmesi; Android derleme/lint. Tasarım görseli gerçek uygulama veya cihaz kabulü yerine geçmez.
