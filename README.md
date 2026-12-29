<p align="center">
  <img src="docs/icon.png" width="96" alt="">
</p>

<h1 align="center">FC Weekend League Overlay</h1>

<p align="center">
  EA SPORTS FC yayınları için <b>Weekend League (FUT Champions)</b> galibiyet / mağlubiyet sayacı.<br>
  Skoru oyun ekranından <b>otomatik</b> okur, OBS'te animasyonlu bir overlay olarak gösterir.<br>
  <sub>Geliştiren: <a href="https://github.com/firsth">firsth</a></sub>
</p>

<p align="center">
  <img src="docs/animasyon.gif" width="640" alt="WIN / LOSS animasyonu">
</p>

---

## İçindekiler
- [Özellikler](#özellikler)
- [Nasıl çalışıyor?](#nasıl-çalışıyor)
- [Gereksinimler](#gereksinimler)
- [Kurulum](#kurulum)
- [OBS ayarları](#obs-ayarları)
- [İlk kullanım: otomatik okumayı başlatma](#ilk-kullanım-otomatik-okumayı-başlatma)
- [Kontrol paneli](#kontrol-paneli)
- [Overlay seçenekleri](#overlay-seçenekleri)
- [Stream Deck ve kısayollar](#stream-deck-ve-kısayollar)
- [Gelişmiş: maç sonu ekranını öğreterek sayma](#gelişmiş-maç-sonu-ekranını-öğreterek-sayma)
- [Güncellemeler](#güncellemeler)
- [Sorun giderme](#sorun-giderme)
- [Kaynaktan derleme](#kaynaktan-derleme)
- [Proje yapısı](#proje-yapısı)
- [Gizlilik](#gizlilik)

---

## Özellikler
- **Otomatik skor:** Champions menüsündeki *Performans* panelini (Galibiyetler / Yenilgiler / Kalan) yazı tanıma (OCR) ile okur. Overlay her zaman oyundaki sayıyla aynıdır.
- **Kendiliğinden sıfırlanır:** Yeni haftada oyun 0-0 gösterince overlay de 0-0 olur.
- **Animasyonlu overlay:** Galibiyette kalkan döner, sol taraf yeşil bir panelle dolar ve "WIN" yazısı belirir. Mağlubiyette aynısı sağda kırmızıyla oynar.
- **Yanlış okumaya karşı korumalı:** Sayılar ancak *Galibiyet + Yenilgi + Kalan = 15* tutuyorsa ve iki kez üst üste aynı okunursa uygulanır.
- **DC / Hile işaretleme:** Elinde olmadan kaybettiğin maçları (internet kopması, rakibin hilesi) işaretlersin, overlay'de kırmızı tarafın altında *DC 1 · HİLE 2* olarak görünür.
- **Elle kontrol:** +WIN, +LOSS, geri al, sıfırla ve elle ayarla butonları OBS içinde bir dock olarak durur.
- **15 maç sınırı:** 15 maç dolunca yeni sonuç eklenmez.
- **Kolay kurulum:** Tek bir `WLOverlay.exe`. Python yoksa kendisi kurar, gereken her şeyi ilerleme çubuğuyla indirir.
- **Otomatik güncelleme kontrolü:** Yeni sürüm yayınlanınca uygulama açılışta sorar, onaylarsan kendini günceller.
- **Ek OBS eklentisi gerekmez:** OBS 28 ve sonrasında hazır gelen OBS WebSocket kullanılır.

<p align="center">
  <img src="docs/onizleme.png" width="560" alt="Overlay görünümü">
</p>

## Nasıl çalışıyor?
EA'nın Weekend League sonuçlarını veren herkese açık bir API'si yok. Bu yüzden uygulama:

1. OBS WebSocket üzerinden oyun kaynağının (capture kartı veya oyun yakalama) görüntüsünü birkaç saniyede bir alır.
2. Görüntüde Champions menüsünün *Performans* panelini arar. Panelin yerini bir kez bulduktan sonra hatırlar.
3. Galibiyet / Yenilgi / Kalan sayılarını okur ve skoru günceller.
4. Overlay (OBS tarayıcı kaynağı) skoru yerel sunucudan alır ve değişince animasyonu oynatır.

Skor maç biter bitmez değil, **maçtan sonra Champions menüsüne dönünce** güncellenir. Anında güncelleme istersen panelden +WIN / +LOSS'a basabilir ya da [maç sonu ekranını öğretme](#gelişmiş-maç-sonu-ekranını-öğreterek-sayma) özelliğini açabilirsin.

## Gereksinimler
| | |
|---|---|
| İşletim sistemi | Windows 10 / 11 (64-bit) |
| OBS Studio | 28 veya üstü (OBS WebSocket dahili) |
| Python | Gerekmez. Yoksa uygulama kendisi kurar. Varsa 3.10 – 3.14 (64-bit) kullanılır. |
| İnternet | Yalnızca ilk kurulumda (Python, paketler ve OCR modelleri, toplam ~150 MB) |
| Oyun dili | Türkçe veya İngilizce arayüz |

## Kurulum
1. [Releases](../../releases) sayfasından en son **`WLOverlay.exe`** dosyasını indir.
2. Dosyaya çift tıkla.
   - Windows *"Bilinmeyen yayımcı"* uyarısı verirse **Ek bilgi → Yine de çalıştır** de. Exe dijital olarak imzalı olmadığı için bu uyarı çıkar.
3. Bilgisayarında uygun Python yoksa *"Python bulunamadı"* ekranı açılır. **Python'u kur ve devam et** butonuna bas.
   Python python.org'dan indirilir ve yalnızca bu uygulama için kurulur. Yönetici izni gerekmez, diğer programları etkilemez.
4. Gerekli bileşenler ilerleme çubuğuyla kurulur (internet hızına göre 1-5 dakika). *Ayrıntıları göster* ile kurulum kaydını görebilirsin.
5. Kurulum bitince çalışma ekranı açılır. Overlay ve kontrol paneli linkleri burada **Kopyala** butonlarıyla hazırdır.

Sonraki açılışlarda direkt çalışma ekranı gelir.

- Pencereyi **simge durumuna küçültürsen** sistem tepsisinde çalışmaya devam eder. Simgeye çift tıklayarak geri açabilirsin.
- Pencereyi **kapatırsan** overlay durur.
- **Masaüstü kısayolu** butonuyla kısayol oluşturabilirsin.
- Tüm veriler `%LOCALAPPDATA%\WLOverlay` klasöründe durur. Uygulamayı kaldırmak için bu klasörü ve exe'yi silmen yeterli.

> **Python'u kendin yönetmek istersen:** depoyu indirip `start.bat` dosyasını çalıştırabilirsin. Bu, aynı sunucuyu konsol penceresinde başlatır (Python'un kurulu ve PATH'te olması gerekir).

## OBS ayarları

### 1. WebSocket sunucusunu aç
OBS → **Araçlar → WebSocket Sunucu Ayarları**
- **WebSocket sunucusunu etkinleştir** kutusunu işaretle.
- **Bağlantı bilgilerini göster** butonuna basıp şifreyi kopyala. Port genelde `4455`'tir.

### 2. Overlay'i sahneye ekle
OBS → Kaynaklar → **+ → Tarayıcı**
- **URL:** `http://localhost:8765/overlay`
- **Genişlik:** `800` · **Yükseklik:** `180`
- Diğer ayarlara dokunmana gerek yok. Arka plan şeffaftır.

### 3. Kontrol panelini dock olarak ekle
OBS → **Docklar → Özel Tarayıcı Dockları**
- **Dock adı:** `WL` · **URL:** `http://localhost:8765/panel`

Panel OBS'in içinde bir pencere olarak açılır. İstersen normal bir tarayıcıda da açabilirsin.

## İlk kullanım: otomatik okumayı başlatma
1. Kontrol panelinde **Ayarlar**'ı aç, OBS WebSocket şifresini yaz ve **Kaydet**'e bas. Üstte **● OBS bağlı** yazmalı.
2. **Oyun kaynağı** listesinden capture kartını veya oyun yakalama kaynağını seç.
3. Oyunda **Champions** menüsünü aç.
4. Birkaç saniye içinde panelin sağındaki **Otomatik okuma** bölümünde *"Champions paneli izleniyor"* ve *"Son okuma 20:15: 1–0, kalan 14"* gibi bir satır görünür. Bu kadar.

<p align="center">
  <img src="docs/panel-acik.png" width="720" alt="Kontrol paneli (açık tema)">
</p>

**İpuçları**
- Oyun kaynağı sahnede görünür olmalı ve tam ekran olması okumayı kolaylaştırır.
- OBS'te kaynağı kırpar veya taşırsan panelde **Paneli yeniden ara**'ya bas.
- Yayının ortasında başladıysan ve Champions menüsüne henüz dönmediysen skoru **Elle ayarla** ile girebilirsin. İlk menü dönüşünde otomatik okuma zaten doğrusunu yazar.

## Kontrol paneli
Panel üç bölümden oluşur: solda menü, ortada skor ve maç geçmişi, sağda otomatik okuma. OBS dock'u gibi dar bir pencerede bölümler alt alta dizilir.

**Açık / koyu tema:** Sol alttaki **Açık · Koyu** düğmesiyle değiştirilir, seçim hatırlanır.

<p align="center"><img src="docs/panel-koyu.png" width="720" alt="Kontrol paneli (koyu tema)"></p>

| Buton | Ne yapar |
|---|---|
| **+ Galibiyet / + Mağlubiyet** | Skoru elle 1 arttırır (overlay animasyonu oynar). |
| **Geri al** | Son eklenen sonucu geri alır. |
| **•••** | Skoru elle ayarlama (örn. 6-2) ve son yenilgiyi hızlıca DC / Hile / Normal yapma. |
| **Maç geçmişi** | 15 maçın tablosu: sonuç, etiket, saat ve kaynak (Elle / Champions / Maç sonu). Yenilgilerin **Sebep** kutusundan Normal, DC veya Hile seçilir. |
| **Otomatik okuma · Açık** | Champions ekranından okumayı açar / kapatır. |
| **Paneli yeniden ara** | Kayıtlı panel konumunu silip ekranı baştan tarar. |
| **Yeni haftayı başlat** | Skoru 0-0 yapar. Yanlışlıkla basılmasın diye iki kez basmak gerekir. |
| **Gelişmiş / Ayarlar** | Maç sonu ekranını öğretme, OBS bağlantısı ve eşik değerleri. |

## DC ve hile yenilgileri
Bazen maç elinde olmayan bir sebeple kaybedilir: internet kopar (**DC**) ya da rakip **hile** yapar. Bu yenilgiler yine yenilgi olarak sayılır (oyun da öyle sayar) ama işaretleyebilirsin:

1. Panelde **Maç geçmişi** kartına git.
2. Yenilginin satırındaki **Sebep** kutusundan **DC** veya **Hile** seç. En son yenilgi için **•••** menüsündeki **DC / Hile** butonları da kullanılabilir.
3. Overlay'de kırmızı tarafın altında turuncu **DC** ve mor **HİLE** etiketleri sayılarıyla belirir. `?dots=1` açıksa ilerleme noktaları da aynı renklere döner.

<p align="center"><img src="docs/dc-hile.png" width="560" alt="DC / Hile etiketleri"></p>

İşaretler otomatik skor okumasında silinmez. Yeni haftada skor sıfırlanınca onlar da sıfırlanır.

## Overlay seçenekleri
Tarayıcı kaynağı URL'sine eklenebilen parametreler:

| Parametre | Örnek | Açıklama |
|---|---|---|
| `scale` | `?scale=1.5` | Overlay'i büyütür / küçültür. Kaynak boyutunu da aynı oranda ayarla. |
| `dots` | `?dots=1` | Altta 15 maçlık ilerleme noktalarını gösterir. |
| `tags` | `?tags=0` | DC / Hile etiketlerini gizler. |
| `test` | `?test=win` veya `?test=loss` | Skoru değiştirmeden animasyonu bir kez oynatır. |

Birden fazla parametreyi `&` ile birleştirebilirsin: `http://localhost:8765/overlay?scale=1.2&dots=1`

**Kendi logon:** Kalkanın ortasında kendi logonu göstermek için şeffaf bir PNG'yi (150×180 oranında) `logo.png` adıyla `%LOCALAPPDATA%\WLOverlay\app\web\` klasörüne koy.

## Stream Deck ve kısayollar
Şu adresler tarayıcıda açılınca ilgili işlemi yapar. Stream Deck'in **Sistem → Web Sitesi** eylemine *"arka planda GET isteği"* seçeneğiyle verebilirsin:

| Adres | İşlem |
|---|---|
| `http://localhost:8765/api/win` | +1 galibiyet |
| `http://localhost:8765/api/loss` | +1 mağlubiyet |
| `http://localhost:8765/api/loss?reason=dc` | +1 mağlubiyet, DC olarak |
| `http://localhost:8765/api/tag?reason=dc` | Son yenilgiyi DC işaretle (`reason=cheat` → Hile, parametresiz → Normal) |
| `http://localhost:8765/api/undo` | Geri al |
| `http://localhost:8765/api/reset` | Sıfırla |
| `http://localhost:8765/api/state` | Güncel skor (JSON) |

## Gelişmiş: maç sonu ekranını öğreterek sayma
Skoru maç biter bitmez arttırmak istersen panelin **Gelişmiş** bölümünü kullanabilirsin:

1. Maç sonu ekranı geldiğinde canlı görüntü üzerinde, WIN ile LOSS'u en iyi ayıran bölgeyi fareyle seç (sarı kutu). Skor rakamları gibi her maç değişen alanları seçme.
2. Ekran galibiyetse **Bu ekranı WIN olarak öğret**, mağlubiyetse **LOSS olarak öğret** butonuna bas.
3. Her biri için 2-3 örnek öğretirsen daha sağlam çalışır. Yanlış örneği ✕ ile silebilirsin.

WIN / LOSS çubukları anlık benzerliği gösterir. Beyaz çizgi eşiktir. Bir sonuç sayıldıktan sonra ekran kapanana ve 90 saniye geçene kadar tekrar sayılmaz. Champions okuması zaten doğru sayıyı sonradan eşitlediği için iki yöntem birlikte sorunsuz çalışır.

## Güncellemeler
Uygulama her açılışta (v1.1.0 ve sonrası) bu deponun [Releases](../../releases) sayfasındaki son sürümü kontrol eder. Daha yeni bir sürüm varsa şu pencere açılır:

- **Şimdi güncelle:** Yeni exe ilerleme çubuğuyla indirilir, eskisinin yerine konur ve uygulama kendiliğinden yeniden başlar. Ayarların ve skorun korunur.
- **Daha sonra:** Bir sonraki açılışta tekrar sorar.
- **Bu sürümü atla:** O sürüm için bir daha sormaz (daha yeni bir sürüm çıkınca yine sorar).

Elle kontrol etmek için pencerenin sağ üstündeki **Güncellemeleri denetle** bağlantısını ya da sistem tepsisi menüsünü kullanabilirsin.

> v1.0.0 kullanıyorsan bu özellik sende yok. Bir kereliğine yeni sürümü [Releases](../../releases) sayfasından indirip eskisinin yerine koyman yeterli. Sonraki güncellemeleri uygulama kendisi bulur.

### Yeni sürüm yayınlamak (geliştirici için)
1. Değişiklikleri `main` dalına gönder.
2. GitHub'da **Releases → Draft a new release** aç, `v1.2.0` gibi yeni bir etiket oluştur (önceki sürümden büyük olmalı) ve **Publish release**'e bas.
3. GitHub Actions exe'yi etiketteki sürüm numarasıyla derler ve sürüme `WLOverlay.exe` olarak ekler (birkaç dakika sürer).
4. Kullanıcıların uygulaması bir sonraki açılışta yeni sürümü görür.

## Sorun giderme
| Belirti | Çözüm |
|---|---|
| Panelde "OBS'e bağlanılamadı" (WinError 10061) | OBS açık mı? WebSocket sunucusu etkin mi? Şifre ve port doğru mu? |
| Champions ekranı okunmuyor | Doğru oyun kaynağı seçili mi? Kaynak sahnede görünüyor mu? **Paneli yeniden ara**'ya bas. Kaynak çok küçük veya bulanıksa tam boy kullan. |
| Skor maç sırasında değişmiyor | Normal. Skor maçtan sonra Champions menüsüne dönünce güncellenir. |
| Overlay görünmüyor | WLOverlay açık mı (sistem tepsisine bak)? Tarayıcıda `http://localhost:8765/overlay` adresini aç. |
| Kurulum yarıda kaldı | İnterneti kontrol edip **Tekrar dene**'ye bas. Olmazsa `%LOCALAPPDATA%\WLOverlay\venv` klasörünü silip uygulamayı yeniden aç. |
| "OCR kütüphanesi yok" | Uygulamayı kapatıp aç. Olmazsa yukarıdaki gibi `venv` klasörünü sil. |
| Maç sonu öğretme yanlış sayıyor | Bölgeyi daralt, **Ayarlar**'dan eşleşme eşiğini 0.93'e çıkar. Panelden **Geri al**. |

## Kaynaktan derleme
`WLOverlay.exe`, uygulama dosyalarını içine gömen küçük bir C# (WinForms, .NET Framework 4.8) başlatıcıdır. Windows'ta veya Linux'ta [.NET 8 SDK](https://dotnet.microsoft.com/download) ile derlenebilir:

```bash
bash launcher/build.sh      # çıktı: ./WLOverlay.exe
```

`main` dalına yapılan her push'ta GitHub Actions exe'yi derler ve *Artifacts* olarak ekler. Bir Release yayınlandığında exe, etiketteki sürüm numarasıyla derlenip o sürüme otomatik eklenir.

Sunucuyu Python ile doğrudan çalıştırmak için:

```bash
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
.venv\Scripts\python wl_server.py
```

## Proje yapısı
```
wl_server.py          Yerel HTTP sunucu, OBS WebSocket bağlantısı, maç sonu ekranı algılama
champions_ocr.py      Champions "Performans" panelini okuma (RapidOCR)
web/overlay.html      OBS tarayıcı kaynağı (tasarım + animasyonlar)
web/panel.html        Kontrol paneli (OBS dock)
launcher/             WLOverlay.exe kaynak kodu (C# WinForms)
start.bat             Python'u kendin yönetiyorsan alternatif başlatıcı
KURULUM.md            Kısa kurulum rehberi (uygulama içinden açılır)
```

Çalışırken oluşan `config.json` (OBS şifresi dahil) ve `data/` (skor, öğretilen ekranlar) yalnızca senin bilgisayarında durur ve depoya eklenmez.

## Gizlilik
- Her şey bilgisayarında çalışır. Sunucu yalnızca `127.0.0.1` adresini dinler.
- Ekran görüntüleri diske kaydedilmez ve hiçbir yere gönderilmez (öğrettiğin küçük şablon görüntüleri hariç, onlar da yalnızca yerelde durur).
- İnternet yalnızca ilk kurulumda Python, Python paketleri ve OCR modellerini indirmek için kullanılır.

---

<sub>Geliştiren: [firsth](https://github.com/firsth). Bu proje EA veya EA SPORTS FC ile bağlantılı değildir. Tüm ticari markalar sahiplerine aittir.</sub>
