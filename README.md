# PatiDesk

Ekranınızın üzerinde yaşayan, sevimli, yumuşak çizimli ve düşük kaynak tüketimli interaktif masaüstü kedisi uygulaması — **Windows** ve **Android Tablet/Telefon** sürümleri aynı repoda.

## Klasör Yapısı

- [`windows/`](./windows) — Windows 10/11 masaüstü sürümü (`.NET 8`, WinForms, `UpdateLayeredWindow`, çoklu monitör)
- [`android/`](./android) — Android 8.0+ tablet ve telefon sürümü (Kotlin, Jetpack Compose, VSync `Canvas` overlay, `AudioTrack`)

Hazır Android kurulum dosyasını (**`PatiDesk-Tablet.apk`**) sağdaki **Releases (`v1.0.0`)** bölümünden indirebilirsiniz.

## Ortak Özellikler

- **7 Kedi Cinsi:** Turuncu Tekir, Smokin, Siyah Kedi, Kar Beyaz, Kaliko, Gri Tekir, Siyam
- **1–3 Kedi Aynı Anda:** Her kedinin kendi ismi, cinsi ve aksesuarı
- **7 Canlı Aksesuar:** Yok, Papyon, Çıngıraklı Tasma, Mavi Fular, Parti Şapkası, Mini Gözlük, Pembe Çiçek
- **6 Sürüklenebilir Dekor:** Kaktüs, Dumanlı Kahve Fincanı, Yün Yumağı, Mama Kabı, Monstera Bitkisi, Mini Gece Lambası
- **Mevsim Efektleri:** Kapalı, Otomatik, Kış (Kar), İlkbahar (Kiraz Çiçeği), Yaz (Ateş Böceği), Sonbahar (Yaprak)
- **8 Ses Paketi:** Karışık, Minik Yavru, Klasik, Mırıl/Trill, Kalın & Sakin, Uykulu Kadife, Melodik Lo-Fi, Meraklı Mır?
- **6 Adet 3 Renkli Tema:** Lavanta & Nane, Sakura & Altın, Okyanus & Kehribar, Orman & Bal, Gökyüzü & Şeftali, Kehribar & Adaçayı
- **Etkileşim:** Tek tık sevme (kalp + miyav/mırlama), çift tık zıplama, sürükleyip boşluğa bırakınca kapitone pastel minderde uyku, yün yumağı fırlatma ve birlikte oyun

## Android Sürümü (`android/`)

- **Pil dostu mimari:** Tek bir donanım hızlandırmalı VSync `SceneOverlayView` katmanı; hareket/sürüklemede `60/120 Hz` akıcı, dinlenirken `~10.5 FPS`, ekran kapalıyken `0 FPS / %0 CPU`.
- **Ses:** `AudioAttributes.USAGE_MEDIA` (`STREAM_MUSIC`) kullanır; dokunma/sistem sesleri kapalı tabletlerde bile miyav ve mırlama net çalar.
- **Derleme:**
  ```bash
  cd android
  ./gradlew assembleDebug
  ```
  Çıktı APK: `android/app/build/outputs/apk/debug/app-debug.apk`
- **Minimum gereksinim:** Android 8.0 (`minSdk 26`), *Üstte Gösterme* izni.

## Windows Sürümü (`windows/`)

- **Sıfır dış bağımlılık:** `.NET 8` + Win32 `UpdateLayeredWindow` ile piksel bazlı şeffaflık; tam ekran oyun/video açıkken otomatik gizlenir.
- **Derleme:**
  ```bash
  cd windows
  dotnet build -c Release
  ```
- **Ayar dosyası:** `%LocalAppData%\PatiDesk\settings.json`

## Lisans / Not

Bu repo kişisel proje olarak paylaşılmıştır.
