# Görsel Stil

Karar (18.10.2026): oyun **pixel-art**. Sebep: tek geliştirici, tasarımcı yok; LPC karakter animasyonları ve kıyafetleri hazır; AI eşya ikonları palete çekilerek uydurulabilir; web build hafif kalır.

## Ölçek

- Tile: **32×32 px**. Karakter kare boyutu: **64×64** (LPC).
- Eşya ikonu: 128×128 üretilir, oyunda 32 / 48 / 96 px gösterilir (en yakın komşu ölçekleme).
- Kamera: Stardew gibi hafif üstten, tam sayı zoom (bir çizim pikseli = tam sayıda ekran pikseli). Varsayılan zoom `ekran yüksekliği / 768`'in en yakın tam sayısıdır, hedef yaklaşık 24 tile yükseklik (01.12.2026, Onur: daha geniş alan görünsün; Öneri). Tam sayı yüzünden ekrana göre değişir: 768p'de 24, 1080p'de yaklaşık 34, 1440p'de 22.5 tile. Fare tekerleği en uzak seviyeden başlayan 3 seviye arasında gezer, seçim saklanır; hiçbir seviye her yana 32 tile'dan fazlasını göstermez; ekran köşeleri de sunucu görüş yarıçapının (36 tile, Öklid) içinde kalır. Kod: `client/Assets/Scripts/World/CameraZoom.cs`.
- `client/Assets/Art/` altındaki her görsel otomatik olarak 32 PPU, point filtre, sıkıştırmasız içe aktarılır (`client/Assets/Editor/PixelArtImporter.cs`).

## Kaynaklar

- Harita ve karakterler: LPC. Harita tile'ları **LPC Revised** (github.com/ElizaWy/LPC) paketinden, lisansı **OGA-BY 3.0**: isim verilir, share-alike yok. Eski LPC parçaları (CC-BY-SA / GPL) kullanılırsa değiştirilen çizimler aynı lisansla paylaşılır. Kredi listesi: `content/CREDITS.md`.
- LPC'de olta animasyonu yok. Geçici çözüm (**Öneri**): atış için LPC `Legacy - Swing` kareleri, bekleme için `Idle`; olta ve misina kodla çizilir (şamandıra gibi). Kalıcısı Faz 7 öncesi çizdirilir: 4 yön × atış / bekleme / çekme.
- AI eşya ikonlarında ve **binalarda** kullanılır (binalar 16.11.2026'dan beri, aşağıda "Binalar: Gemini ile üretim"). Zemin ve geçişler bugün kodla çizilir, çünkü tile kenarları birbirine oturmalı. Karar 30.11.2026 (Onur): iç mekan zeminleri, arka duvarlar ve kıyı geçişi önce Gemini'de denenir ve `tools/pixel-art/tile_check.py` kontrolünden geçmeden oyuna girmez; tutmazsa kodla çizilir (`araclar/harita-asset-promptu.md` "Zemin ve duvar").
- **Zemin (13.11.2026, Onur):** çimen, toprak ve kar tile'ları kodla çizilir: `tools/pixel-art/ground.py` → `client/Assets/Art/Custom/Ground/` (32 px dikişsiz dokular ×8 çeşit, çimen-toprak / kar-çimen / kar-toprak için 16'şar parçalık köşe tabanlı geçiş). Çimen onaylandı. Kar, kum, su ve taş döşeme de aynı dosyada; her geçişten 3 çeşit, kenarlar çeşitler arasında ortak. Geçişler: çimen-toprak, kar-çimen, kar-toprak, kum-çimen, kum-su, taş-çimen, taş-kum. Henüz haritaya bağlı değil.
- **Yumuşatma (13.11.2026, Onur):** kodla çizilen parçalar sert, "cetvelle çizilmiş" durmasın diye son adımda `tools/pixel-art/soften.py` uygulanır: seçici kontur (dış hat yüzeyin kendi renginin koyusu), merdiven köşelerinde ara ton, zıt iç sınırlarda ince geçiş. (16.11.2026: kodla çizilen bina ve eşyalar kaldırıldı, yerine Gemini görselleri kullanılıyor.)
- **Mobilya bakışı (13.11.2026, Onur):** eşyalar "önden-üst" bakışla çizilir: üst yüz açık, ön yüz koyu, aralarında koyu çizgi, etrafında kalın koyu kahve kontur (`#3a2418`), perspektif daralması yok, yüzey başına 2-3 ton. 3/4 perspektifli çizim (daralan arkalık, yan yüzler) 2D/düz durduğu için bırakıldı.
- Eşyalar: AI (Perchance), her eşya ayrı görsel → Item Art Studio (arka plan silme, 128×128, palete çekme) → ortak palet.

## Tutarlılık kuralları

- **Tek renk paleti:** Resurrect 64 (karar 18.10.2026), dosyası `content/palette.hex`. Eşya ikonları Item Art Studio'da bu palete çekilir.
- Arayüz pixel-art, ahşap ve kağıt teması (defter hissi).
- Efektler oyunu canlı gösterir: su parıltısı, balık sıçraması, Pristine parlaması, "Yeni keşif!" kartı.

## Arayüz tasarımı (Öneri)

- Faz 1–6: kodla çizilen kendi UI kitimiz (aşağıda) + Claude'un çizdiği yerleşim taslakları.
- Faz 7'den önce: freelance pixel artist ile özel UI kit, logo ve Steam kapak görselleri. Aynı pakete olta animasyonu, plaj bankı ve (gerekirse) Pazar Panosu eklenir.

## UI kiti (karar 28.10.2026)

Hazır paket yerine kodla çizilen kendi kitimiz: `tools/ui-kit/make_ui_kit.py` → `client/Assets/Art/UI/` (66 parça). Önizleme: `docs/gorsel/ui-kit-onizleme.png`. Ekran taslakları proje dosyalarında (`ui/pencereler/`, `ui/giris-akisi/`).

- Tema: **ahşap çerçeve + adaçayı keten** (karar 28.10.2026). Ahşap Resurrect 64: `45293f` `7a3045` `9e4539` `cd683d` `e6904e`; keten `b2ba90` / `92a984`; açık yüzey (yuva, kart) `c7dcd0`.
- **Pencereler** (çanta, defter, profil, arkadaşlar, takas, ayarlar, sunucu listesi): `window`, tahta çerçeve, **düz, beyaza yakın krem zemin** (`faf7ef`, 31.10.2026 Onur: keten deseni kalktı, ten rengine kaçmasın); pencere içindeki bölümler zeytin yeşili kutuda (`card`, `b2ba90`), gölge. Başlık çerçevenin üstündeki ahşap plakada, pencere plakadan sürüklenir. Çanta zemini hafif saydam.
- **Alt bar**: `hud_bar` düz, opak adaçayı `374e4a`; üstündeki butonlar `button_flat_*`.
- **Oyun üstünde duran küçük kutular** (chat geçmişi, sol / sağ üst bilgi, isim etiketi, bilgi kutusu): `box_dark`, saydam koyu. Sağ tık menüsü `menu` + `menu_highlight`.
- Pencere içi satırlar (arkadaş, sunucu): `card`.
- Butonlar 32×16 ve 16×16, `wood` / `green` (onay, satın al) / `red` (sil, sat) × normal, hover, pressed, disabled.
- Eşya yuvası 40×40 (32 px ikon), Tier rengi çerçevede: Common `9babb2`, Rare `4d9be6`, Epic `a884f3`, Legendary `f79617`, Mythic `e83b3b`.
- **Köşeler (31.10.2026, Onur):** kitteki bütün kutular (pencere, buton, yuva, kart, alan, balon) hafif yuvarlak köşeli. Tek ayar: `tools/ui-kit/make_ui_kit.py` içindeki `CORNER` (kit pikseli, şimdi 2); değişince kit yeniden üretilir, hepsi birlikte değişir.
- **Eşya yuvaları** her kenarda aynı: 2 piksel kenar (Tier rengi, seçiliyse altın) + 1 piksel iç halka, tek yönlü gölge yok.
- **Yazı:** tek font (`client/Assets/Resources/Fonts/`, şimdi Press Start 2P) ve tek yazı bileşeni (`GameText`); boyutlar fontun 8 piksel ızgarasına yuvarlanır, sahte kalın / italik yok (`docs/araclar/ui-uygulama.md`, Ortak yazı).
- 9-slice kenarları `ui-borders.json`'da; `PixelArtImporter` içe aktarırken uygular. Desenli parçalar (pencere, sekme) Unity'de **Image Type: Tiled** ile kullanılır, uzatılırsa keten deseni esner. Düz parçalar Sliced olabilir.
- Renk ya da parça değişince script düzenlenir ve yeniden çalıştırılır; PNG'ler elle düzenlenmez.
- Henüz yok: pixel font (Türkçe harfli), HUD ve emote ikonları (Perchance), logo.

Örnek ekran: `docs/gorsel/ornek-ekran.png`.

## Bildirimler (29.10.2026)

Mockup'lar: sağ üstte yığın ve ekran ortasında bannerlar. Hepsi `box_dark` kutusu, solda renkli ikon karesi, altta süre çubuğu.

- **Yığın (sağ üst, HUD'un altı):** aynı anda en fazla 4 kutu görünür, yenisi üste girer, fazlası "+N bildirim daha" olur. Üstüne gelince süre durur, tıklayınca kapanır.
- **Renk = önem:**
  - Kırmızı: bir şey engelleniyor (çanta dolu, bağlantı koptu). Süre yok, durum düzelince kendi kapanır.
  - Sarı: dikkat (enerji az, olta yıpranıyor). 5 sn.
  - Altın: para veya ödül (tezgahta satış). 5 sn.
  - Yeşil: bilgi (arkadaş isteği, defter ilerlemesi). 4 sn. Butonlu olanlar (Kabul) tıklanana kadar kalır.
- **Seviye atlama:** ekran ortasında pencere, 5 sn sonra kapanır, oyun durmaz. Açılan ödülleri (enerji sınırı, olta, alan) gösterir.
- **Nadir av duyurusu:** üst ortada şerit, **herkese** gider. Sadece Epic ve üstü (Epic ve üstü eşiği Öneri), item'ın tier rengiyle. Karar: sunucudaki herkese gider. Aynı oyuncu için art arda duyuru birleşir. Sohbet kutusundaki Sistem satırı da düşer.
- **Defter kaydı:** ilk kez tutulan item için, sadece oyuncuya.
- **Bağlantı koptu:** kırmızı şerit, yeniden bağlanma sayacı; bu sürede istek gönderilmez.
- Bildirim metinleri sunucu mesajıdır, client kod tabanlı çevirir. Bildirimler ham Float değerini veya fiyat bilgisini sızdırmaz (nadir av duyurusu sadece kondisyon adını taşır).

## Binalar: Gemini ile üretim (16.11.2026, Onur onayı)

Binalar ve büyük eşyalar Gemini'de üretilir, `tools/pixel-art/clean_ai.py` ile oyuna oturtulur. Örnek ve stil referansı: `client/Assets/Art/Custom/Buildings/balikci_gemini.png` (kaynak `tools/pixel-art/ai-src/balikci_gemini.png`).

- **Açı:** düz önden, tepeden-önden RPG bakışı. Ön cephe kameraya dümdüz bakar, çatı hafif üstten görünür. İzometrik yok, yan duvar görünmez. Zemin karoları ve LPC karakterler bu açıda.
- **Stil:** tombul kırmızı kiremit, koyu mor-kahve ahşap, sıcak turuncu pencere ışığı, 1 px koyu mor-kahve kontur, ışık sol üstten. Gerçek piksel ızgarası (128×128 ızgara, 8x nearest büyütme), yumuşatma ve gradyan yok.
- **Prompt kalıbı:** iki referans görsel eklenir: açı için bizim bir bina, stil için `balikci_gemini`. Sadece içerik cümlesi değişir:
  ```
  Redraw the building from the first image as <İÇERİK>, keeping EXACTLY its camera angle: straight front view of a top-down RPG, the front facade faces the camera flat, the roof is seen from slightly above, NOT isometric, NOT rotated, no side wall visible.
  Use the colors, chunky rounded roof tiles, dark purple-brown wood and warm mood of the second image.
  Details: <DETAYLAR>.
  TRUE pixel art: draw it on a 128x128 pixel grid, every pixel is a hard square of one flat color, then upscale 8x with nearest neighbor. No anti-aliasing, no gradients, no blur, no noise, no soft shadows. Limited palette of about 32 colors. 1-pixel dark purple-brown outline around shapes. Light comes from the top-left.
  Pure white background, building only, no ground tile, no grass patch, no text.
  ```
- **Temizleme:** `UP=2 python3 clean_ai.py ai-src/<ad>.png ../../client/Assets/Art/Custom/Buildings/<ad>.png 9999 <ızgara>`. Gemini'de ızgara ~4.26 px'tir (her görselde ölçülür). **Gemini görselleri kendi renklerini korur (karar 01.12.2026, Onur):** ortak cozy palete çekilmez; sadece sıkıştırma gürültüsü toplanır ve renk sayısı sınırlanır (en fazla `NCOL`, varsayılan 40). Bütün Gemini betiklerinde varsayılan budur; `PALETTE=cozy` eski ortak palete (`cozy_palette.json`) eşler. Kafe seti tek komutla: `python3 teras_kes.py` (cephe, teras prop'ları, mobilya), ardından çit için `python3 fence.py`.
- **Ölçek:** kapı karakterin yaklaşık 1,5 katı.
- Kodla çizilen binalar, doğa ve meydan eşyaları ile Perchance çıktıları 16.11.2026'da kaldırıldı (Onur); oyunda sadece Gemini'den gelenler kalır (balıkçı, kafe, teras mobilyası). Zemin ve geçişler kodla üretilmeye devam eder (`ground.py`, cozy palet).

### Harita seti (21.11.2026)

İlk haritanın bütün yapıları ve süsleri aynı Gemini sohbetinde, balıkçı ve kafe referans görsel olarak eklenip üretildi. Kaynaklar `tools/pixel-art/ai-src/harita/*.jpg`, oyuna oturtma tek komut: `python3 tools/pixel-art/harita_assets.py [ad ...]` (ızgarayı `grid_measure.py` ölçer, Gemini'nin indirilen görsellerinde ~5,12 px; hedef boy ve parça adları scriptin başındaki tabloda). Önizleme: `harita_onizleme.py`, `docs/gorsel/harita-assetleri-gemini.png`.

- **Binalar** (`Art/Custom/Buildings/`): değirmen (statik, kanatlar dönmüyor), banka, atölye, `ev_1` (kerpiç-ahşap), `ev_2` (iki katlı), `ev_3` (göl kenarı mavi kulübe). UP=2, değirmen UP=3.
- **Meydan** (`Plaza/`): çeşme (LPC çeşmenin yerine), pazar panosu, pazar tezgahı (haritada yok, pet tezgahı için hazır), kuyu.
- **Su** (`Water/`): iskele ve derin su platformu (haritada yok: iskele kuzeye uzanıyor, oyundaki LPC iskele doğuya; platform suya yeni bir yürünür alan ister), plaj (şemsiye, şezlong, havlu, kumdan kale, kova), kıyı (saz, nilüfer, kıyı taşları, uzun çimen, büyük kaya).
- **Doğa** (`Nature/`): meşe, çam, elma ağacı, çalı, çiçekli çalı, mantar, kütük, devrik kütük, kayalar, mağara girişi.
- **Süs** (`Props/`): kayık, yön tabelası, sokak lambası, ahşap fener direği, kamp ateşi, kütük oturak, fıçı, sandık, sandık yığını, çuval, saman, el arabası.
- Küçük parçalar UP=1: bir sanat pikseli bir oyun pikseli (LPC karakterle aynı yoğunluk); UP=2 ile ızgara iki katına çıkıp detay kayboluyordu.
- Prompt: tek görselde birden çok parça istenirken "each fully surrounded by white space and not touching" denir, script parçaları satır satır soldan sağa adlandırır.
