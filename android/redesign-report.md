# Android yeniden tasarım — 11 Kasım 2026

- Native Kotlin ekranı: 48dp telemetri şeridi ve alt profil/düzenleme şeridi; dört kısayol, büyük oynat/duraklat alanı, üç ses tuşu. Lacivert/mavi/mercan/mint, Canvas ile çizilen simgeler. Düzen 568×320dp küçük yatay telefon hedeflenerek oranlandı; gerçek cihaz görsel kabulü ana ajan tarafından yapılır.
- Yerel `deck_profiles` SharedPreferences içinde 20 adede kadar profil: oluşturma, seçme, adlandırma ve son profil hariç silme. Sekiz konumun tamamı için izinli eylem, 22 karakter özel ad, simge ve renk seçimi. Profil adları 24 karakter ile sınırlandı. Boş ad, Windows etiketini izler.
- Varsayılan uygulama konumları app1–app4 kimliklerini kullanır. Kullanılamayan eylem devre dışıdır; görünen Düzenle girişi çevrimdışıyken de kullanılabilir. Eski host'ta olmayan app3/app4 yürütülmez. Telefon asla EXE yolu veya komut satırı göndermez.
- USB/TLS eşleştirme ve Api.kt değişmedi. Komut gönderme sırasında kilit; yaşam döngüsü/ekran nesli denetimleri korunur. Bağlantı kopunca telemetri ve izinli eylemler temizlenir. Komut geri bildirimi USB durumundan ayrı alt şerittedir.
- CPU/GPU dokunuşunda sensör ayrıntıları, RAM dokunuşunda bildirilen bellek ayrıntıları açılır. Resolution/limit/threshold meta verileri sıcaklık gibi gösterilmez; geçersiz/pozitif olmayan sıcaklıklar en yüksek değere katılmaz. RAM temizleme ve gerçek oynatma/sessiz durumu eklenmedi.

## Doğrulama

- `testDebugUnitTest`: 3/3 geçti. İzin listesi dışındaki eylem/yolun etkisizleştirilmesi, bozuk/kısa profilin sekiz konuma tamamlanması, geçerli kişiselleştirmenin ve ad sınırlarının korunması. Önce normalizasyon iskeletiyle üç beklenen başarısızlık gözlendi, ardından davranış uygulandı.
- `assembleDebug`: geçti, uygulama 0.2.0 / versionCode 2. APK: `app/build/outputs/apk/debug/app-debug.apk`.
- `lintDebug`: geçti; 0 hata, 33 uyarı. Uyarılar Türkçe yerel metinler, Android 7 için korunan eski API'ler, özel sertifika güven yöneticisi, özel View oluşturucuları/çizim nesneleri ve bağımlılık/sürüm önerileri içerir.
- Yapı ortamı: JAVA_HOME `C:/Users/USER/.jdks/jdk-21.0.12.1+1`, ANDROID_HOME `C:/Users/USER/AppData/Local/Android/Sdk`, GRADLE_USER_HOME `C:/Users/USER/Documents/Codex/2026-11-10/omnex-x20/work/gradle-home`; wrapper ile `testDebugUnitTest assembleDebug lintDebug --offline`.
- Gerçek cihazda profil kalıcılığı, uzun etiket, diyalog kaydırma, bağlantı kesilmesi ve dokunma geometrisi ana ajan kabulünü bekler. JVM testleri Android SharedPreferences/JSON dosyasının gerçek cihaz disk davranışını doğrulamaz.

## Değişen kaynaklar

`app/build.gradle.kts`, `MainActivity.kt`, yeni `DeckUi.kt`, `DeckProfile.kt`, `DeckPreferences.kt`, `src/test/.../DeckProfileTest.kt`. Host veya diğer proje dosyaları değiştirilmedi.

## Görsel sadakat düzeltmesi

İlk cihaz ekranı kullanıcı tarafından görsel referansa uymadığı için reddedildi. Onaylı görsel ile `outputs/qa-redesign/dashboard.png` doğrudan karşılaştırıldı. Kartlar Canvas ile orantılı çizime geçirildi: büyük sol simgeler, kısa görsel önayar adları, iki satırlı oynatma başlığı, koyu oynatma dairesi ve kırpılmış sağ yaylar; dolu hoparlör simgeleri, çift eğik mavi/mercan çizgi ve beyaz OMNEX logosu; tek satırlı telemetri/ayraçlar; vektör masaüstü ve düzenle simgeleri; merkezlenmiş sayfa sayısı eklendi. Sistem yazı ölçeklemesinin kart geometrisini bozması giderildi. Dış kenar 4dp, kart kenarı 4dp; sağ oynatma/ses oranı 2.1:1.

Atanmamış app1–app4 kartları tam renkle Tarayıcı/Kod/Müzik/Ekran görüntüsü görsel önayarları gösterir; bunlar kurulmuş uygulama vaadi değildir. Köşe yapılandırma işareti görünür, dokunma tuş düzenleyicisini açar ve Windows EXE ataması açıklanır. Özel adlar korunur. Bağlantısız medya çalıştırılamaz. Basılı kartta anlık aydınlık kaplama vardır. Yalnız hiç değiştirilmemiş eski Masaüstü önayarı yeni ilk simgeye geçirilir.

Görsel düzeltme derlemesi/test/lint başarılıdır; cihaz ekranının son karşılaştırmasını ana ajan yapar. Ana ajan ayrıca yaşam döngüsü ve canlı diyalog yenileme düzeltmelerini bu devirden sonra sahiplenir.
