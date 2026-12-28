# Hafif Müzik

Tarayıcı açmadan YouTube'dan müzik dinlemek için küçük bir Windows uygulaması. İçinde tarayıcı motoru (Chrome/Electron) yoktur.

- Şarkı arama, YouTube ve YouTube Music liste bağlantısı açma
- Sıradaki şarkıya otomatik geçme, karışık çalma, ileri sarma, ses ayarı
- Bilgisayarda saklanan favoriler
- Klavyedeki medya tuşları
- Anlık RAM göstergesi

## Çalıştırma

64 bit Windows 10 veya 11 gerekir, ek program gerekmez.

1. `derle.bat` dosyasına çift tıkla. Windows'un içindeki C# derleyicisi `HafifMuzik.exe` dosyasını üretir ve açar.
2. İlk açılışta **İndir ve kur**'a bas. Yaklaşık 130 MB iner.
3. Masaüstüne gelen **Hafif Müzik** kısayolunu kullan. İndirdiğin klasörü silebilirsin. Kısayolu silersen menüdeki **Masaüstüne kısayol ekle** ile geri getirebilirsin.

Kısayollar: `Ctrl+F` arama, `Enter` seçili şarkıyı çalma, `Boşluk` (liste seçiliyken) duraklatma.

Şarkılar açılmamaya başlarsa sağ üstteki menüden **YouTube desteğini güncelle**'yi seç.

## Nasıl çalışıyor?

| Parça | Görevi | Ne zaman çalışır? |
| --- | --- | --- |
| `HafifMuzik.exe` | Pencere ve liste | Sürekli |
| [mpv](https://mpv.io) | Sesi çalar, görüntüyü hiç açmaz | İlk şarkıdan sonra |
| [yt-dlp](https://github.com/yt-dlp/yt-dlp) | Arama yapar, ses adresini bulur | Birkaç saniye |
| [deno](https://deno.com) | yt-dlp'nin YouTube betiklerini çalıştırır | Birkaç saniye |

Güvenlikle ilgili kararlar:

- Yardımcı programlar resmi GitHub sayfalarından iner. SHA-256 özeti tutmayan dosya silinir.
- Aramaya yazılan metin tek bir argüman olarak kaçırılır, böylece yt-dlp'ye ek komut geçirilemez (`TextUtil.QuoteArg`).
- Yalnızca YouTube adresleri bağlantı sayılır, geri kalan her şey aramadır (`TextUtil.ToTarget`).
- Google hesabına giriş yapılmaz, parola veya çerez okunmaz.

Veriler `%LOCALAPPDATA%\HafifMuzik` klasöründedir. Uygulamayı kaldırmak için bu klasörü ve masaüstündeki kısayolu sil.

## Sınırlar

- Hesaba girmediği için Premium ayrıcalıklarını, kişisel önerileri ve gizli listeleri kullanamaz. Liste "liste dışı" veya "herkese açık" olmalıdır.
- Resmi bir YouTube uygulaması değildir ve YouTube'un kullanım şartlarına uymayabilir.

## Geliştirme

Linux'ta `mono-complete` kuruluyken `./build.sh` testleri çalıştırır ve `dist/HafifMuzik.exe` üretir. Kod, Windows'un içindeki derleyiciyle uyumlu kalması için C# 5 ile sınırlıdır.

`indirme-sayfasi/`, hazır paketin indirildiği tek sayfalık sitedir. Yerelde görmek için: `python3 -m http.server 43817 --bind 127.0.0.1 -d indirme-sayfasi`. Uygulama değişince içindeki `HafifMuzik.zip` ve sayfadaki SHA-256 değeri de yenilenmelidir.
