# Weekend League Win/Loss Overlay (OBS)

Yayında Weekend League skorunu (WIN yeşil tarafta, LOSS kırmızı tarafta) gösteren overlay.
Maç sonu ekranını OBS görüntüsünden tanıyıp skoru **otomatik** arttırır. Yanlış sayarsa tek tıkla düzeltilir.

## Nasıl çalışıyor?
EA'nın Weekend League sonuçlarını veren herkese açık bir API'si yok. Bu yüzden program OBS'teki
oyun görüntüsüne bakar ve **Champions menüsündeki Performans panelini** (Galibiyetler / Yenilgiler / Kalan)
yazı tanıma (OCR) ile okur. Overlay her zaman oyundaki sayıyla birebir aynı olur:
her maçtan sonra menüye dönünce güncellenir, yeni haftada 0-0 görünce kendiliğinden sıfırlanır.
Ekstra OBS eklentisi gerekmez, OBS 28 ve sonrasında hazır gelen **OBS WebSocket** kullanılır.

## 1. Kurulum
**`WLOverlay.exe`** dosyasına çift tıkla. Başka bir şey kurman gerekmez:
- Bilgisayarında uygun bir Python yoksa (3.10 – 3.14, 64-bit) bunu söyleyen bir ekran açılır.
  "Python'u kur ve devam et" dersen python.org'dan indirilip **yalnızca bu uygulama için** kurulur
  (yönetici izni gerekmez, diğer programları etkilemez).
- İlk açılışta gerekli bileşenler ilerleme çubuğuyla kurulur (internet hızına göre 1-5 dk).
- Sonraki açılışlarda direkt çalışır. Pencereyi simge durumuna küçültürsen sistem tepsisinde
  çalışmaya devam eder, kapatırsan overlay durur.
- Penceredeki "Masaüstü kısayolu" butonuyla kısayol oluşturabilirsin.
- Windows "Bilinmeyen yayımcı" uyarısı verirse: **Ek bilgi → Yine de çalıştır**.
- Tüm veriler `%LOCALAPPDATA%\WLOverlay` klasöründe durur.

## 2. OBS WebSocket'i aç
OBS → **Araçlar (Tools) → WebSocket Sunucu Ayarları**
- "WebSocket sunucusunu etkinleştir" işaretle
- **Bağlantı bilgilerini göster** → şifreyi kopyala (port genelde 4455)

## 3. Linkler
Uygulama penceresinde overlay ve kontrol paneli linkleri "Kopyala" butonlarıyla hazır.

## 4. Overlay'i sahneye ekle
OBS → Kaynaklar → **+ → Tarayıcı (Browser)**
- URL: `http://localhost:8765/overlay`
- Genişlik: `800`, Yükseklik: `180`
- İstersen altta 15 maçlık ilerleme noktaları için: `http://localhost:8765/overlay?dots=1`
- Boyut için sahnede sürükleyerek büyütebilir ya da `?scale=1.5` ekleyebilirsin.
- Animasyonu denemek için: `http://localhost:8765/overlay?test=win` veya `?test=loss` (skoru değiştirmez).
- Kalkanın ortasında kendi logonu istersen şeffaf bir PNG'yi `web/logo.png` adıyla `%LOCALAPPDATA%\WLOverlay\app\web` klasörüne koy (150x180 oranında).

## 5. Kontrol panelini OBS'e dock olarak ekle
OBS → **Docklar (View → Docks) → Özel Tarayıcı Dockları (Custom Browser Docks)**
- Ad: `WL`, URL: `http://localhost:8765/panel`

Panelde:
- **+ WIN / + LOSS / Geri al** → elle düzeltme
- **Yeni hafta (sıfırla)** → her hafta sonu başında bas (yanlışlıkla basılmasın diye iki kez basman gerekir)
- **Elle ayarla** → örn. yayını ortasında açtıysan 6-2 gibi direkt yaz
- 15 maç dolunca yeni sonuç eklenmez.

## 6. Otomatik algılamayı kur (bir kerelik)
1. Panel → **Ayarlar** → OBS şifresini yaz → Kaydet. Üstte "● OBS bağlı" yazmalı.
2. **Oyun kaynağı** listesinden capture kartını / oyun yakalama kaynağını seç.
3. Oyunda **Champions** menüsünü aç. Birkaç saniye içinde panelde
   "Panel konumu biliniyor" ve "Son okuma: 1 – 0 · kalan 14" gibi bir satır görünür. Bu kadar.

Notlar:
- Okunan sayılar ancak Galibiyet + Yenilgi + Kalan = 15 tutuyorsa ve iki kez üst üste aynı okunursa uygulanır.
- İlk açılışta OCR modelleri bir kez internetten indirilir (~15 MB).
- OBS'te capture kaynağını kırpar/taşırsan panelden **Paneli yeniden ara**'ya bas.
- Maç sırasında skor değişmez; sayı maçtan sonra Champions menüsüne dönünce güncellenir.
  Daha hızlı istersen +WIN / +LOSS butonlarını ya da "Gelişmiş" bölümündeki maç sonu ekranı öğretmeyi kullanabilirsin.

### Gelişmiş (isteğe bağlı): maç sonu ekranını öğreterek say
Paneldeki "Gelişmiş" bölümünde, maç sonu ekranında WIN/LOSS'u ayıran bölgeyi fareyle seçip
"WIN olarak öğret" / "LOSS olarak öğret" diyerek skoru maç biter bitmez arttırabilirsin.
Champions okuması zaten doğru sayıyı sonradan eşitler, yani ikisi birlikte sorunsuz çalışır.

## Sorun giderme
| Belirti | Çözüm |
|---|---|
| "OBS'e bağlanılamadı" | WebSocket açık mı, şifre/port doğru mu? |
| Champions ekranı okunmuyor | Oyun kaynağı doğru mu? Panelin canlı görüntüsü net mi? "Paneli yeniden ara"ya bas. Kaynak çok küçük/bulanıksa OBS'te tam boy kullan. |
| "OCR kütüphanesi yok" | Uygulamayı kapatıp yeniden aç. Olmazsa `%LOCALAPPDATA%\WLOverlay\venv` klasörünü silip tekrar aç (her şey yeniden kurulur). |
| Maç sonu öğretme saymıyor | Daha küçük/ayırt edici bölge seç, 1-2 örnek daha öğret ya da eşiği 0.85'e indir. |
| Yanlış sayıyor / maç içinde sayıyor | Bölgeyi daralt, eşiği 0.93'e çıkar. Panelden Geri al. |
| WIN ve LOSS karışıyor | Seçtiğin bölge iki ekranda neredeyse aynı. Farklı görünen bir alan seç. |
| Overlay görünmüyor | WLOverlay uygulaması açık mı (sistem tepsisine bak)? Tarayıcıda `http://localhost:8765/overlay` aç. |

## Stream Deck / kısayol
Şu adresleri Stream Deck'in "Website" eylemine (arka planda aç) verebilirsin:
`http://localhost:8765/api/win`, `/api/loss`, `/api/undo`, `/api/reset`

## Dosyalar
- `wl_server.py` → sunucu + algılama, `champions_ocr.py` → Champions paneli okuma
- `web/overlay.html` → overlay tasarımı, `web/panel.html` → kontrol paneli
- `config.json` → ayarlar (ilk çalıştırmada oluşur), `data/` → skor ve öğretilen ekranlar
