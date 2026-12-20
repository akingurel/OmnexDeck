# Omnex Deck — ikincil pencereler tasarım önerisi

Tarih: 12 Kasım 2026. Durum: tasarım seçenekleri; uygulama veya yeni APK teslimi değildir.

## Model çalışması ve karar sahipliği

Claude Code mevcut kullanıcı oturumuyla çalıştırıldı. Sonuç metadata'sı Fable çağrısında `claude-fable-5-2`, Opus çağrısında `claude-opus-5-5` doğruluyor. İkisine de `--effort medium` verildi. Fable yönlendirme brief'i oluşturdu, Opus üç yapısal yaklaşımı değerlendirdi; Codex mevcut kod ve cihaz sınırlarıyla sonuçları denetledi. Yalnız dar tasarım brief'i gönderildi, çalışma alanına yazma veya araç kullanımı verilmedi.

Ham raporlar: `outputs/qa-polish/fable-direction.json`, `outputs/qa-polish/opus-concepts.json`. Bunlar tasarım girdileridir, doğrulanmış uygulama şartnamesi yerine geçmez.

## Değişmeyen kararlar

- Android 7 Kotlin native, Windows WinForms; USB-only, loopback ve TLS pinning.
- Ana ekran: üst CPU/GPU/RAM/süpürge, solda dört kısayol, sağda oynatma ve üç ses kontrolü. Tam sekiz tuş.
- Gerçek renkler `DeckUi.kt`: zemin #070E24, lacivert #112A63, mavi #0D49FF, mercan #FF565B, mint #70F3BD, ikincil yazı #97AACC.
- Telefon profilleri yereldir; dört EXE ataması host üzerinde ortaktır. Makro/OBS/mikrofon eklenmez.
- Eski/eksik sıcaklık veya sensör değeri sıfır değildir. Anlık ölçüm olmayan süslü grafik çizilmez.

## Önerilen yaklaşım

Sekmeli tam ekran düzenleyici: yatay üst araç çubuğu ve Ad / Eylem / Simge / Renk bölümleri. Küçük önizleme her bölümde kalır. Geniş önizleme yalnız yer yeterliyken gösterilir; klavye açıldığında gizlenir. Telefonun yaklaşık 568×320dp alanında, Android gezinme çubuğu açıkken de en az 48dp dokunma hedefi korunur. Seçim sırasında cihaz komutu gönderilmez; önizleme sadece yerel taslağı gösterir.

Karşılaştırma alternatifleri: iki bölmeli form, yerinde düzenleme. İlkinde alanlar kaydırma ister; ikincisinde klavye ve alt panel ana görünümü sıkıştırır. Sekmeli yaklaşım bu nedenle önerilir.

## Pencere ve davranış kapsamı

| Yüzey | Tasarım / işlev değişikliği | Kabul ölçütü |
|---|---|---|
| Ana ekran durumu | Uzun alt hata yerine kısa bağlantı etiketi; ayrıntıya dokunarak ulaşma | 520dp genişlikte kırpılma yok; renk yanında metin var |
| Tuş seçimi | Sekiz tuşun tamamını gösteren görsel seçim; işlem göndermeyen düzenleme modu | Tuşların hepsi erişilebilir; numara ile ana ekrandaki yer eşleşir |
| Tuş editörü | Ad/eylem/simge/renk sekmeleri, yerel önizleme, açık Kaydet/Vazgeç | 22 karakter sınırı; klavye açıkken alan ve Kaydet erişilir; Vazgeç kaydı değiştirmez |
| Eylem seçimi | Çevrimdışı ve atanmamış EXE durumlarını ayıran açıklamalar | Kullanılamayan eylem sebebi doğru; yeni ağ/API yetkisi yok |
| Simge/renk | Mevcut on simge ve dört renk görsel seçilir | Seçili işareti yalnız renge dayanmaz; yanlış yeni seçenek yok |
| Profiller | Profil listesi ile yönetim işlemlerini ayır; etkin profil belirgin; yerel/ortak ayar notu | 24 karakter, 20 profil limiti ve son profilin silinememesi korunur |
| Profil adı/silme | Alan yanında hata; silmede hedef profil adı ve açık iptal | Boş ad kaydedilmez; geri/iptal veri değiştirmez |
| CPU/GPU | Gruplu, okunaklı sensör satırları ve güncellik bilgisi | Host'tan gelmeyen alan üretilmez; veri eskidiğinde açık diyalog da temizlenir |
| Bellek | Kısa açıklama, kullanımı öne alan görünüm, ayrı çalışıyor/sonuç/hata durumları | Sahte yüzde yok; host yanıtındaki önce/sonra ve süreç sayıları gösterilir |
| RAM sonucu | Önce/sonra/anlık fark açık hiyerarşi; azalma ve artma doğru yazılır | Kalıcı hızlanma iddiası yok; bekleme süresi host politikasına uyar |
| USB ve eşleştirme | Durum, sonraki adım ve yeniden eşleştirmeyi ayır; kod girişi ve sertifika karşılaştırması okunur | Otomatik yeniden güvenme yok; pin uyuşmazlığı engelleyici |
| Windows ana panel | Bağlantı durum şeridi ve Bağlantı / Sensörler / Kısayollar bölümleri | Ölçeklenme ve klavye odağı; pencere kapanınca mevcut tepsi davranışı |
| Windows eşleştirme | Açık süre/kod durumu, okunaklı sertifika kimliği; telefonu unut işleminde hedefli onay | Tam parmak izi erişilir, kısaltma doğrulamayı bozmaz |
| Windows kısayollar | Dört EXE satırı, açık atandı/atanmadı, Gözat/Temizle, ortak atama notu | Yol kısaltılsa da tamamı erişilir; salt izinli eylem sözleşmesi değişmez |

## Ajan önerilerine uygulanan düzeltmeler

- Fable'ın 11 tuş ve 6×2 listesi reddedildi: gerçek sayı sekizdir.
- 56dp dikey ray yerine yatay araç çubuğu; gereksiz genişlik kaybı yok.
- Opus'un altı renk önerisi yerine kaynakta bulunan dört renk kullanılacak.
- Sekme yüksekliği doğrudan 48dp olacak. Klavye açıkken büyük önizleme saklanacak.
- Yerinde düzenleme alternatifi ana ekranın asimetrik yerleşimini korumalı; ana ekran 4×2 simetrik ızgaraya dönüşmez.
- Profil minyatürleri yerel veriden üretilebilir; host'tan gelmeyen veri varmış gibi gösterilmez.
- CPU/GPU'nun geçmiş zaman serisi yoktur; sayısal anlık veriler vardır. Bu tur sahte tarihçe eklenmez.
- RAM önce/sonra alanları zaten mevcut; başarı sonucu eksikse sessizce başarı sayılmamalıdır. 30 saniyelik bekleme host'ta uygulanır.

## Doğrulama sınırı

Bu tur kaynak kodu, uygulama ayarı, eşleştirme veya EXE ataması değiştirilmedi. Derleme/test tekrarlanmadı. Gerçek telefon ekranları `outputs/qa-polish` altında. Telefon Omnex ana ekranında, bağlantı bekliyor durumunda bırakıldı. Windows açık pencere envanterinde Omnex bulunmadı; Windows görsel/klavye kabulü ve bağlı sensör/RAM sonuç durumu bu tur doğrulanmadı.
