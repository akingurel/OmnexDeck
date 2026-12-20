<!-- 18 Aralık 2026: gpt-6.3-astra (Astra 6.3) salt okunur tasarım incelemesi; kullanıcı istedi. Uygulama notları PROJECT-STATUS.md içinde. -->
# Omnex Deck — Spotify ve uygulama sayfaları tasarım yönergesi

**Tasarım hedefi:** Spotify, Omnex içerisinde kendine ait bir kontrol yüzeyi olan ilk uygulama olacak. Kullanıcı müziği değiştirirken oynatıcıyı kaybetmeyecek, koleksiyonunda gezinirken ana ekrana dönmek zorunda kalmayacak.

## 1. Spotify’a giriş ve çıkış

Ana ekrandaki Spotify tuşu uygulamanın ana giriş noktası olsun.

| Durum | Dokununca gerçekleşecek işlem |
|---|---|
| Spotify açık, hesap bağlı | Doğrudan Spotify sayfasını aç. |
| Spotify kapalı, hesap bağlı | Windows’ta Spotify’ı bir kez başlat, eşzamanlı olarak kontrol sayfasını aç. |
| Hesap bağlı değil | Mevcut uygulama açma davranışını koru. Bağlantı yönergesini göster. |
| USB bağlantısı yok | Komut gönderme. “Bilgisayar bağlantısı bekleniyor.” göster. |

- Host, `/v2/status` içerisinde mevcut `spotify` alanına ek olarak `spotifyRunning` döndürsün. Windows sürecinin çalışmasıyla oynatıcı kullanılabilirliğini ayrı değerlendir.
- Spotify tuşunun sağ üstüne 14 dp boyutunda küçük bir sayfa simgesi ekle. Kontrol sayfası bulunan uygulamalar bu işaretle tanınsın.
- Alt çubuktaki nota düğmesini kaldır. Kazanılan 56 dp’yi profil ve sayfa adına dağıt. Spotify tuşu bulunmayan profiller için Ses ve medya ekranında **Spotify’ı aç** seçeneğini koru.
- Uzun basma mevcut tuş düzenleyicisini açmaya devam etsin.

Spotify, `StudioActivity` içerisinde ana görünümün yerini alan immersive tam ekran bir View olsun. `DeckSheet` Dialog kullanımından çıkarılsın.

`followForeground`, uygulama sayfası açıkken geçiş yapmasın. Çıkışta önceki profil ve sayfa geri gelsin. Mevcut otomatik hedefi tüketerek yeni bir odak değişimine kadar kullanıcının seçimini koru.

## 2. Bilgi mimarisi ve ekran yerleşimi

568 × 320 dp ekran için iki sütunlu, sabit bir düzen kullan.

| Alan | Ölçü |
|---|---:|
| Üst başlık | 568 × 48 dp |
| Yatay dış boşluklar | 12 dp |
| Gövde üst ve alt boşluğu | 8 dp |
| Sol oynatıcı | 264 × 256 dp |
| Sütun aralığı | 12 dp |
| Sağ içerik alanı | 268 × 256 dp |

**Üst başlık:** Solda geri oku, 22 dp Spotify logosu ve 17 sp yarı kalın Spotify başlığı. Ortada 12 sp aktif cihaz adı. Sağda 48 × 48 dp Arama ve Sıradaki düğmeleri. Henüz desteklenmeyen düğmeleri gösterme.

**Sol sütun:** Kalıcı Şimdi çalan alanı.

**Sağ sütun:** 48 dp yüksekliğinde yatay bölüm seçici ve altında 208 dp kaydırılabilir içerik.

Bölüm sırası:

1. **Listeler** — varsayılan açılış.
2. **Beğenilenler** — doğrudan kayıtlı şarkılar.
3. **Son çalınanlar** — yakın geçmiş.
4. **Sık dinlenenler** — kişisel dinleme alışkanlıkları.

`TabBar` bileşenine kaydırılabilir, içerik genişliğine göre ölçülen bir varyant ekle. Sekme metinleri 13 sp, yatay iç boşluk 12 dp, seçili sekmenin altında 3 dp mint çizgi kullan. Seçilen sekmeyi otomatik görünür konuma getir.

Günlük Karışım ve Haftalık Keşif erişimi doğrulanmadan bu isimleri kullanma. Sık dinlenenler için `/me/top/tracks` ve `user-top-read` iznini değerlendir.

## 3. Şimdi çalan alanı

Sol panel tek parça `#112A63` yüzey, 16 dp köşe yarıçapı ve 8 dp yatay iç boşluk kullansın.

- **Kapak ve bilgi — 116 dp:** Solda 104 × 104 dp kapak, 12 dp köşe. Sağında 12 dp boşlukla şarkı adı 17 sp yarı kalın, en fazla iki satır. Sanatçı 13 sp soluk metin. Altında 48 dp dokunma alanlı kalp.
- **İlerleme — 48 dp:** İnce 4 dp mint çizgi, 12 dp beyaz tutamak. Geçen ve toplam süre 12 sp. Sürüklerken süreyi anlık güncelle, komutu bırakınca gönder.
- **Kontroller — 56 dp:** Karıştır, önceki, oynat/duraklat, sonraki, tekrar. Dıştaki dört kontrol 48 dp, merkezdeki mavi dairesel kontrol 56 dp. Toplam genişlik 248 dp.

Kalan 36 dp’yi dikey boşluklara dağıt.

`StudioIcons` içerisine karıştır, tekrar, tek şarkı tekrarı ve kalp simgelerini ekle. Aktif modlar mint, beğenilen şarkı mercan dolgulu kalp kullansın. Tekrar döngüsü kapalı → liste → tek şarkı olsun. Tüm simgelere durumlarını açıklayan `contentDescription` ver.

## 4. Koleksiyon ve içerik davranışı

**Çalma listelerinde satır düzeni kullan.** 133 liste bulunan hesapta uzun isimleri ve şarkı sayılarını okuyabilmek öncelikli.

- Satır yüksekliği 52 dp, kapak 40 × 40 dp, köşe 7 dp, metin aralığı 10 dp.
- Başlık 14 sp yarı kalın, sanatçı veya şarkı sayısı 12 sp.
- Dört tam satır aynı anda görünür olsun.
- Çalan öğede mint başlık, sol kenarda 3 dp şerit ve küçük ekolayzır simgesi kullan.
- Listeye dokununca sağ sütun şarkılara dönüşsün. Sekme alanının yerini geri oku, liste adı ve **Tümünü çal** alsın. Geri dönüşte kaydırma konumunu koru.
- 100 şarkıyı aşan listelerde “İlk 100 şarkı gösteriliyor” bilgisini ver.

| Durum | Gösterilecek içerik |
|---|---|
| Yükleniyor | Dört sabit iskelet satırı |
| Çalan yok | “Bir şarkı seçerek başla.” |
| Spotify kapalı | “Spotify bilgisayarda kapalı.” ve Aç düğmesi |
| Hesap bağlı değil | “Bilgisayarda Studio → Ses ve medya bölümünden Spotify’a bağlan.” |
| Premium gerekli | “Bu işlem Spotify Premium gerektiriyor.” |
| Boş koleksiyon | “Henüz beğendiğin bir şarkı yok.” |
| Veri hatası | “İçerik yüklenemedi.” ve Yeniden dene |

## 5. Görsel ferahlık ve performans

Mevcut ekranlardaki çift kapatma kontrolünü, açıklama alt başlığını, ayrı cihaz satırını, yazılı karıştır/tekrar düğmelerini ve her satırın kalın kart görünümünü kaldır.

Zemin `#070E24`, ikincil metin `#97AACC` olsun. Parlak maviyi ana oynatma eylemine ayır. Liste satırlarında normal durumda şeffaf yüzey, basıldığında lacivert vurgu kullan.

Sol `ScrollView` kaldırılmalı. Sağ içerikte `RecyclerView` veya görünür satırları yeniden kullanan `ListView` tercih edilmeli. Şarkı değişiminde tüm listeyi yeniden oluşturma. Mevcut kapak önbelleğini ve dört saniyelik sorgulamayı koru. İlerlemeyi sorgular arasında yerel olarak ilerlet.

## 6. Gelecekteki uygulamalar için ortak kalıp

`AppPage` ve `AppPageRegistry` yapısını oluştur. Host katalog kimliğini kararlı bir entegrasyon anahtarıyla eşleştir. Tuşun görünen adına bağımlılık kurma.

| Uygulama | Sol durum alanı | Sağ içerik |
|---|---|---|
| Spotify | Oynatıcı | Koleksiyon, geçmiş |
| Discord | Ses bağlantısı, mikrofon | Sunucular, kanallar |
| OBS | Yayın ve kayıt durumu | Sahneler, kaynaklar |
| YouTube Music | Oynatıcı | Listeler, geçmiş |

Bunlar gelecekteki entegrasyonlar için yerleşim örnekleridir. Her uygulama kendi veri sağlayıcısını, kontrollerini ve desteklenen yeteneklerini tanımlasın. Başlık, geri dönüş, bağlantı durumları ve ölçüler ortak kalsın.

## 7. Uygulama öncelikleri

**İlk tur**

- Tuştan giriş ve ortak sayfa altyapısı. Erişim sorununu çözer.
- Immersive görünüm ve sabit oynatıcı. Kesilen kontrolleri görünür kılar.
- Liste yenilemesi ve satırların yeniden kullanımı. Gezinmeyi hızlandırır.
- Beğenilenler ve kalp. `user-library-read` ve `user-library-modify` izinleriyle yeniden giriş gerektirir. Kullanıcının temel koleksiyon ihtiyacını karşılar.

**İkinci tur**

- Sık dinlenenler. Kişiselleştirilmiş içerik sağlar.
- Sıradaki ve sıraya ekle. Çalan müziği kesmeden seçim yaptırır.
- Arama, albümler ve Spotify ses seviyesi. Ek kullanım senaryolarını tamamlar.

**Kabul ölçütü:** Venus E3 üzerinde sistem çubukları gizliyken beş oynatma kontrolü ve dört içerik satırı aynı anda görünmeli. Hiçbir temel oynatma işlemi dikey kaydırma gerektirmemeli.

---

Mevcut beş kaynak dosyası ve üç ekran görüntüsü incelendi. Ölçüler tasarım önerisidir, cihazda uygulanıp doğrulanmadı. Kod değiştirilmedi, dosya yazılmadı.

