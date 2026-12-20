# Windows Studio görsel kontrolü — 12 Kasım 2026

## İncelenen durum
- Canlı pencere: Omnex Deck Studio 0.4.0; çalışan uygulama src/Omnex.Host/bin/Debug/net10.0-windows10.0.19041.0/OmnexDeck.exe.
- İncelenen pencere görüntüsü 1282 × 852 piksel. Bu kabul outputs içindeki önceki 0.3.0 tesliminin kabulü değildir.
- Düzenleyici, Sistem, Ses ve medya, Bağlantı bölümleri canlı ekranda görüntülendi.
- Önizlemede oynat/duraklat tuşu seçildi; özellikler paneli ve alt kısmı kaydırılarak incelendi. Eylem çalıştırılmadı.
- Başlangıçta uygulanmamış değişiklikler vardı; Uygula/Geri al kullanılmadı. Kaynak kod ve kullanıcı ayarları değiştirilmedi.

## Sonuç
Ana bölüm geçişleri çalışıyor. Genel yerleşimde ana kart çakışması yok. Bağlantı ekranındaki cihaz, eşleştirme, sertifika ve sürüm kartları görünür. Düzenleyicide etiket, eylem, simge, renk, boyut ve alt işlemler kaydırılarak erişilebilir.

Görsel kusurlar:
1. Ses ve medya: uzun çıkış aygıtı adı kapalı seçim kutusunda kesiliyor. Kartın boş genişliği daha iyi kullanılabilir; tam ad ayrıca gösterilebilir.
2. Sistem: sensör tablosunun Ekran kartı (GPU) grup başlığı koyu arka planda çok düşük kontrastlı.
3. Düzenleyici: Tuş özellikleri panelinde dikey kaydırmaya ek yatay kaydırma çubuğu oluşuyor; sağ kenardaki boyut kontrolü kenara dayanıyor. Panel iç genişliği ve boşlukları düzenlenmeli.

## Ayrı işlevsel gözlemler ve sınır
- CPU yükü, GPU yükü/sıcaklığı ve RAM güncelleniyor. CPU sıcaklığı yok; Sistem ekranı erişilemiyor uyarısını gösteriyor.
- USB yönlendirildi durumu görünür; Bağlantı ekranı bunun telefonun çevrimiçi olduğunu doğrulamadığını ve bu oturumda telefondan profil kaydı alınmadığını açıkça belirtiyor.
- Gerçek ses çıkışı, mikrofon, RAM temizleme, eşleştirme, EXE başlatma veya telefona uygulama bu kontrolde test edilmedi.
- Farklı DPI/ekran çözünürlükleri test edilmedi.
- Görsel inceleme tamamlandı; yukarıdaki üç kusur açık. Kusursuz görsel kabul verilmedi.

## CPU sıcaklığı takip kontrolü
Aynı oturumda Sistem > Yetkili sensör okuyucusunu aç akışı açıldı. Sonraki canlı ekran gözleminde okuyucu etkin, durum Canlı ve CPU Core (Tctl/Tdie) 70,3 °C / CCD1 66,1 °C olarak göründü; üst CPU kartında 70 °C geri geldi. Başlatma öncesinde ayrı okuyucu etkin değildi. Kaynak kod değiştirilmedi. Bu gözlem Windows paneli içindir; telefon bu takipte ayrıca kontrol edilmedi.
