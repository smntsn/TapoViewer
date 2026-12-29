# TapoViewer

**Tapo (TP-Link) RTSP kameraları için modern, çoklu dil destekli masaüstü izleyici.**
Çoklu görünüm, tam ekran, yüzen (PiP) pencere, kayıt, anlık fotoğraf, ağ taraması ve
gece/gündüz temaları — tek bir hafif uygulamada.

<p>
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-2ea44f">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10.0-512BD4">
  <img alt="Avalonia" src="https://img.shields.io/badge/Avalonia-12.2-8A2BE2">
  <a href="LICENSE"><img alt="Lisans: GPLv3" src="docs/badges/gplv3-127x51.png"></a>
  <a href="../../releases/latest"><img alt="Son sürüm" src="https://img.shields.io/github/v/release/smntsn/TapoViewer?label=indir"></a>
</p>

> **Lisans: GNU General Public License v3.0 (GPLv3) veya sonrası.**
> Bu program özgür yazılımdır: kopyalayabilir, değiştirebilir ve dağıtabilirsiniz;
> ancak türev çalışmalar **aynı GPLv3 lisansıyla açık kaynak** olarak dağıtılmalıdır.

![TapoViewer ana pencere](docs/screenshots/main-dark.png)

---

## İndirme

Derlenmiş paketler (self-contained, .NET kurulumu gerektirmez):

| Platform | Dosya | Not |
| --- | --- | --- |
| Windows x64 | [`TapoViewer-1.1.0-win-x64.zip`](../../releases/latest) | `TapoViewer.exe` olarak çalıştırın |
| Linux x64 | [`TapoViewer-1.1.0-linux-x64.zip`](../../releases/latest) | `chmod +x TapoViewer` sonra çalıştırın |

> Paketler [Releases](../../releases/latest) sayfasındadır. ffmpeg/ffprobe ayrıca kurulmalıdır (aşağıya bakın).

---

## Ekran görüntüleri

| Açık tema | Dil seçimi |
| --- | --- |
| ![Açık tema](docs/screenshots/main-light.png) | ![Dil menüsü](docs/screenshots/language-menu.png) |

| Tam ekran | Yüzen pencere (PiP) |
| --- | --- |
| ![Tam ekran](docs/screenshots/fullscreen.png) | ![Yüzen pencere](docs/screenshots/floating.png) |

> Ekran görüntülerindeki kamera kareleri gizlilik için bulanıklaştırılmıştır.

---

## Özellikler

- **Çoklu kamera görünümü** — kart tabanlı grid, kartları yakınlaştırma (%80–%200).
- **Canlı RTSP akışı** — ffmpeg ile TCP üzerinden düşük gecikmeli görüntü; kare düşünce otomatik yeniden bağlanma yok, akış durumu kart üzerinde gösterilir.
- **Tam ekran** — karta tıklayın; fare tekerleği ile zoom, sürükleyerek gezinme, `+ / -` tuşları, "Orijinal" ile sıfırlama.
- **Yüzen (PiP) pencere** — her zaman üstte, sabitlenebilir, konumu/boyutu hatırlanan, tam ekran ile tek tıkla geçiş.
- **Video kaydı (MP4)** — tek tuşla kayıt; Tapo'nun `pcm_alaw` sesi otomatik AAC'ye çevrilir.
- **Anlık fotoğraf (JPG)** — hızlı yakalama, kayıt bildirimine tıklayınca klasörde gösterilir.
- **Ağ taraması** — alt ağdaki RTSP (554) kameraları bulur, ilerleme/iptal ve otomatik listeye ekleme.
- **11 arayüz dili** — canlı değişim, sistem dili varsayılanı, kalıcı seçim:

  🇬🇧 English · 🇨🇳 中文 · 🇮🇳 हिन्दी · 🇪🇸 Español · 🇫🇷 Français · 🇸🇦 العربية ·
  🇧🇩 বাংলা · 🇵🇹 Português · 🇷🇺 Русский · 🇵🇰 اردو · 🇹🇷 Türkçe
- **Gece/gündüz teması** — güneşten aya dönen "sunset" sahneli anahtar; tema kalıcı.
- **Arayüz efektleri** — cam (glass) paneller, yumuşak gölgeler, akıcı geçişler; Windows'ta acrylic bulanıklık.
- **Bayraklı dil menüsü** — wireframe dünya düğmesiyle açılan, seçili dili işaretleyen açılır menü.
- **Dayanıklılık** — akış koptuğunda, tarama sırasında ve açılışta çökme/donma yok; hatalar loglanır.
- **Ayarlar** — kullanıcı/şifre, son bulunan IP'ler, tema, dil, yüzen pencere geometrisi JSON'da saklanır.

---

## Gereksinimler

- **ffmpeg + ffprobe** (PATH'te veya yaygın kurulum klasörlerinde)
  - Windows: [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) ya da `winget install ffmpeg`
  - Ubuntu/Debian: `sudo apt install ffmpeg`
  - Fedora: aşağıdaki **Fedora / H.264 notuna** bakın
  - Arch: `sudo pacman -S ffmpeg`
- Windows 10/11 x64 veya modern bir Linux masaüstü (X11/Wayland; paket X11 kütüphanelerine ihtiyaç duyar: `libx11-6 libice6 libsm6 libfontconfig1 libxrandr2`).
- Kamera: Tapo C200/C220 (veya RTSP destekli herhangi bir Tapo modeli).

### Fedora / H.264 notu (önemli)

Fedora'nın varsayılan `ffmpeg-free` paketinde patent kısıtları nedeniyle **H.264 çözücü (decoder) yoktur**.
Bu durumda uygulama "h264 yok" / "Decoder (codec h264) not found" hatası verir. Tam ffmpeg için
RPM Fusion deposunu ekleyip paketi değiştirin:

```bash
# 1) RPM Fusion (free) deposunu ekle
sudo dnf install https://mirrors.rpmfusion.org/free/fedora/rpmfusion-free-release-$(rpm -E %fedora).noarch.rpm

# 2) ffmpeg-free yerine tam ffmpeg kur (önerilen)
sudo dnf swap ffmpeg-free ffmpeg --allowerasing

# Alternatif: ffmpeg-free'yi koruyup eksik kodekleri ekle
# sudo dnf install libavcodec-freeworld

# 3) Doğrula
ffmpeg -hide_banner -decoders | grep -i h264
```

Doğrulama çıktısında `h264  H.264 / AVC ...` satırını görmelisiniz. Ardından TapoViewer'ı
kapatıp yeniden açın (ffmpeg yolu açılışta bir kez taranır).

> Silverblue/Kinoite gibi immutable sistemlerde: `sudo rpm-ostree install ffmpeg` + yeniden başlatma.

---

## Kullanım

1. Uygulamayı açın; kullanıcı adı ve şifreyi girin (Tapo hesabı, ör. `administrator`).
2. **Alt Ağ** seçip **IP Tara** ile ağdaki kameraları bulun; bulunanlar otomatik olarak listeye eklenir.
3. Karta tıklayın: **tam ekran**. Karttaki düğmeler: `Fotoğraf`, `Kayıt`, `Yüzen`, `Kaldır`.
4. Sağ alttaki dünya simgesiyle dili, güneş/ay anahtarıyla temayı değiştirin.

| Kısayol / Hareket | İşlev |
| --- | --- |
| Karta tıklama | Tam ekran |
| Fare tekerleği (tam ekran) | Zoom |
| Sürükleme (tam ekran) | Pan |
| `+` / `-` | Zoom in / out |
| `Orijinal` düğmesi | Zoom ve pan sıfırlama |
| Yüzen pencerede üzerine gelme | Kontrol çubuğunu gösterir |
| `📌` | Her zaman üstte sabitleme |

---

## Ayarlar ve dosya konumları

| Platform | Ayarlar | Loglar | Kayıtlar |
| --- | --- | --- | --- |
| Windows | `%APPDATA%\TapoViewer\settings.json` | `%APPDATA%\TapoViewer\logs\` | `%USERPROFILE%\Pictures\TapoViewer\` |
| Linux | `~/.local/share/TapoViewer/settings.json` | `~/.local/share/TapoViewer/logs/` | `~/Pictures/TapoViewer/` |

---

## Kaynaktan derleme

```bash
git clone https://github.com/smntsn/TapoViewer.git
cd TapoViewer
dotnet build -c Release
dotnet run -c Release
```

### Paketleme

```bash
# Windows x64
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=None -o dist/win-x64

# Linux x64
dotnet publish -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=None -o dist/linux-x64
```

---

## Proje yapısı

```
TapoViewer/
├─ App.axaml(.cs)            # tema kaynakları, global stiller
├─ MainWindow.axaml(.cs)     # ana pencere, kartlar, dil menüsü, overlay'ler
├─ FloatingCameraWindow.*    # yüzen (PiP) pencere
├─ FullscreenCameraWindow.*  # tam ekran pencere
├─ ConfirmDialog.cs          # onay penceresi
├─ Controls/
│  ├─ AdaptiveButtonBar.cs   # dile göre genişleyen kart buton çubuğu
│  └─ ThemeSwitch.cs         # sunset sahneli gece/gündüz anahtarı
├─ Localization/*.json       # 11 dilde arayüz metinleri
├─ Services/
│  ├─ LocalizationService.cs # dil yönetimi + canlı değişim
│  ├─ SettingsService.cs     # JSON ayarlar
│  ├─ NetworkDiscoveryService.cs
│  ├─ FFmpegService.cs / FFprobeService.cs / RecordingService.cs
│  └─ LoggerService.cs
├─ ViewModels/
└─ Assets/                   # uygulama simgesi, bayraklar
```

---

## English (summary)

TapoViewer is a cross-platform desktop viewer for Tapo (TP-Link) RTSP cameras built with
.NET 10 and Avalonia. It provides a multi-camera grid, a fullscreen viewer with
zoom/pan, an always-on-top Picture-in-Picture window, MP4 recording, JPG snapshots,
LAN discovery, 11 UI languages with live switching, and dark/light themes with a
sunset-styled day/night switch.

**Requirements:** ffmpeg/ffprobe on `PATH`; Windows 10/11 x64 or a modern Linux x64 desktop.
On **Fedora**, the default `ffmpeg-free` package lacks the H.264 decoder. Enable RPM Fusion and swap
the package: `sudo dnf install https://mirrors.rpmfusion.org/free/fedora/rpmfusion-free-release-$(rpm -E %fedora).noarch.rpm`
then `sudo dnf swap ffmpeg-free ffmpeg --allowerasing`; verify with `ffmpeg -decoders | grep -i h264`.

**License:** GNU General Public License v3.0 (or later). This is free software: you may run, study,
share and modify it, but derivative works must be distributed under the same GPLv3 license with full
source code. See [LICENSE](LICENSE).
**Download:** see [Releases](../../releases/latest) for self-contained `win-x64` and `linux-x64` packages.
**Build:** `dotnet build -c Release` and `dotnet run -c Release`.

Settings are stored in `%APPDATA%\TapoViewer\settings.json` (Windows) or
`~/.local/share/TapoViewer/settings.json` (Linux); captures go to `Pictures/TapoViewer`.

---

## Sorumluluk reddi

Bu proje TP-Link/Tapo ile bağlantılı değildir; bağımsız bir topluluk çalışmasıdır.
Kameralarınızı yalnızca yetkili olduğunuz ağlarda kullanın. Varsayılan kimlik bilgileri
kaynak kodda saklanmaz; ayarlar yerel olarak tutulur.

## Lisans

<p>
  <a href="LICENSE"><img alt="GNU GPLv3 - Free as in Freedom" src="docs/badges/gplv3-with-text.png"></a>
</p>

**TapoViewer, GNU General Public License v3.0 (veya sonrası) ile lisanslanmıştır.**
Tam lisans metni: [LICENSE](LICENSE) · Resmî metin: <https://www.gnu.org/licenses/gpl-3.0.html>

Bu lisans size şu hakları verir:

- Programı **çalıştırma, inceleme, paylaşma ve değiştirme** özgürlüğü (ticari kullanım dahil).
- Değiştirilmiş sürümleri **dağıtma** hakkı — ancak:
  - Türev çalışma **GPLv3 ile** lisanslanmalı ve **tam kaynak kodu** sağlanmalıdır.
  - Değiştirilen dosyalar ve tarihler açıkça belirtilmelidir.
  - Lisans metni ve telif bildirimleri korunmalıdır.
- Dağıtılan ikili dosyalar için **kaynak kodun nereden alınacağı** belirtilmelidir
  (bu projede: bu depo ve Releases sayfasındaki "Source code" arşivleri).

**Yapamayacaklarınız:** Kodu kapalı kaynak bir ürüne dönüştürmek, GPLv3 dışında bir
lisansla dağıtmak veya kullanıcıların değiştirilmiş sürümü çalıştırmasını engelleyen
donanım/yazılım kilitleri koymak (anti-tivoization).

Program **hiçbir garanti olmadan** sunulur ("AS IS"); yazar(lar) kullanımdan doğan
zararlardan sorumlu tutulamaz.

> Copyright (C) 2026 smntsn — Bu program özgür yazılımdır; GNU Genel Kamu Lisansı'nın
> (GPLv3) koşulları altında yeniden dağıtabilir ve/veya değiştirebilirsiniz.
