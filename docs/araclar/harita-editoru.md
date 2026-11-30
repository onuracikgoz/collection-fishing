# Harita Editörü (Unity Tilemap)

Haritayı Unity'de sürükle-bırak ve fırçayla çizersin. Çizdiğin harita oyunun haritası olur; sunucunun bildiği çarpışma ve su da tek tıkla aynı haritadan üretilir (kural 1: sunucu otorite, ikisi aynı olmalı).

> Durum: bulutta yazıldı, Unity editöründe henüz denenmedi. İlk denemede bir menü ya da pencere beklediğin gibi çıkmazsa Console'daki hatayı yaz, düzeltilir.

## Parçalar

| Ne | Nerede |
|---|---|
| Harita prefab'ı (çizdiğin şey) | `client/Assets/Resources/Map/Lake.prefab` |
| Menü | `CollectionGame > Map` (`Assets/Editor/MapAuthoring.cs`) |
| Oyunda gösterim | `MapView` prefab'ı yükler. Prefab yoksa (bugün yok) harita v1'i üretilen veriden kodla çizer (aşağıda "Harita v1 yerleşimi") |
| Çarpışma (sunucu) | `server/src/data/lake-map.ts` (**Export yazar, elle düzenleme**) |
| Çarpışma (client) | `client/Assets/Scripts/World/LakeMapData.cs` (bugün `tools/mapgen/build.py` yazar; Export da yazar) |
| Tile / işaretçi dosyaları | `client/Assets/Map/` |

Harita **224 × 120 tile**: dış alan 160 × 120, doğusundaki şeritte iç mekanlar. Unity'de koordinatlar: x sağa 0..223, y aşağıya doğru **-1..-120** (sunucudaki "satır 0 kuzey" = Unity'de y -1). Scene penceresinde sarı çerçeve haritanın sınırıdır.

## İlk kurulum

1. Unity'de `CollectionGame > Map > Create Map Prefab`. Araç prefab'ı kurar (çimen zemin, düz su gölü, çeşme, işaretçiler) ve açar. Prefab modunda Scene penceresinde haritayı görürsün.
2. `Window > 2D > Tile Palette` aç, **Create New Palette** (örn. `Assets/Map/Palettes/Lake`).
3. Sheet'i parçalara böl: `Assets/Art/LPC/Terrain/terrain_summer.png`'yi seç > `CollectionGame > Map > Slice Selected Textures (32x32)`. Uyarı çıkarsa elle yap: dosyayı seç > Inspector'da **Sprite Mode = Multiple** > **Sprite Editor** > Slice > Type **Grid By Cell Size**, 32 × 32 > Slice > Apply. Sonra dosyanın yanındaki oka basıp parçaları aç, **tümünü seçip palete sürükle**. Unity her parça için bir tile kaydeder (`Assets/Map/Tiles/` seç). Aynısını başka sheet'ler için de yap.
4. İşaretçi karelerini de palete sürükle: `Assets/Map/Markers/water-tile.asset` (mavi) ve `blocked-tile.asset` (kırmızı).

## Çizim

Hierarchy'de `Lake` altında katmanlar var. Tile Palette'te **Active Tilemap** olarak boyayacağın katmanı seç:

| Katman | Ne için |
|---|---|
| `Ground` | Zemin: çimen, toprak, su, kıyı |
| `Detail` | Zeminin üstündeki düz şeyler: yol, iskele tahtası, çiçek |
| `Above` | Karakterin **önünde** çizilenler: ağaç tepesi, çatı |
| `Water` | **İşaretçi.** Balık tutulabilen su (mavi kare). Yürünemez |
| `Blocked` | **İşaretçi.** Kimsenin basamayacağı yer (kırmızı kare): bina, çeşme, ağaç gövdesi, çit |
| `Spawn` | Yeni oyuncunun doğduğu nokta (sarı kare, taşı) |
| `Objects` | Tek tek koyduğun nesneler (ağaç, ev, tabela) |

İşaretçiler (`Water`, `Blocked`, `Spawn`) oyunda görünmez, sadece çarpışmayı belirler. **Görünen su ile `Water` işaretçisi aynı yerde olmalı**; ikisini de sen boyarsın. İskele gibi suyun üstünden **yürünecek** yere `Water` boyama.

### Ağaç, ev, tabela (sürükle-bırak)

1. Resmi Project'ten Hierarchy'de `Lake > Objects` altına sürükle.
2. Üstüne **Add Component > Map Object** ekle. Karakter ağacın arkasından geçerken gizlenir, önünden geçerken görünür.
3. Sprite'ın pivot'u **Bottom** (ayak) olmalı: resmi seç > Sprite Editor > pivotu alta al. Çok parçalı sheet'te (ağaçlar, evler) önce `Slice > Automatic`.
4. Nesnenin bastığı yeri `Blocked` ile kırmızıya boya, yoksa içinden yürünür.

Gemini harita görselleri (değirmen, çeşme, banka, evler, ağaçlar, süsler; `tools/pixel-art/harita_assets.py`) şimdilik sadece kodla çizilen haritada çıkar (yerleri `layout-v1.json` `pieces`, ayak noktası alt orta). Prefab'a geçerken her birini `Objects` altına koy (pivot: x 0.5, y 0), `Map Object` ekle ve `LakeMapData.Blocked`'daki yerlerini `Blocked` olarak boya.

Kısa yol: Project'te bir veya birkaç .png seç, `CollectionGame > Map > Slice Selected Textures (32x32)` ile sheet'i tile parçalarına böl.

## Kaydet ve sunucuya ver

1. Prefab modundan çık (sol üst ok). Kayıt otomatik; kaydetmezse `Ctrl/Cmd+S`.
2. **`CollectionGame > Map > Export (server + client)`**. Sunucu ve client dosyaları yazılır. `Spawn` suyun ya da engelin üstündeyse hata verir.
3. Sunucuyu yeniden başlat: `docker compose up -d --force-recreate server-build nakama`.
4. Play. Prefab'ı boyayıp Export etmezsen Console'da "markers changed after the last export" uyarısı çıkar, yürürken sunucu seni geri çeker.
5. Commit: `Lake.prefab`, `Assets/Map/`, `LakeMapData.cs`, `server/src/data/lake-map.ts` ve `.meta` dosyaları.

## Harita v1 yerleşimi (`lake.json` üretilir)

`content/maps/lake.json` ve client'ın iki dosyası elle düzenlenmez. Yerleşim `content/maps/layout-v1.json`'dadır; betik onu üretir:

| Üretilen dosya | İçinde | Kim okur |
|---|---|---|
| `content/maps/lake.json` | Harita dosyası (`protokol/dunya.md`) | Sunucu |
| `client/Assets/Scripts/World/LakeMapData.cs` | Boyut, spawn, su ve engel dikdörtgenleri | Client çarpışması, mini harita |
| `client/Assets/Scripts/World/LakeMapDrawing.cs` | Zemin (tile başına bir karakter), güverteler, parçalar, sandalyeler | `MapView` |

```bash
python3 tools/mapgen/build.py          # layout-v1.json -> üç dosya
python3 tools/mapgen/build.py --check  # üçü de güncel mi
python3 tools/mapgen/test_build.py     # betiğin testi (dosyaların güncelliği dahil)
cd server && npm test                  # sunucunun harita kontrolü ve suların bantları
```

> **Unity'deki Export'u çalıştırma.** Yukarıdaki `CollectionGame > Map > Export` prefab akışı içindir: `server/src/data/lake-map.ts`'i (bugün `lake.json`'u okuyan dosya) ve `LakeMapData.cs`'i prefab'dan yeniden yazar.

**Odalar:** yeni oda eklerken alanlar arasında en az `viewLeaveRadius` + 1 (bugün 23) boş tile bırak ve `id`'yi `config.ts` `INTERIORS`'a ekle; ikisini sunucu açılırken ve `npm test`'te kontrol eder. `client/Assets/Resources/Npcs.json` elle düzenlenir; `test_build.py` her NPC'yle kendi alanından konuşulabildiğine ve bankacı, tüccar ve Zanaatkar'la konuşulan her yerden sunucunun işlerini kabul ettiğine bakar (`bank`, `shop`, `craftsman` noktaları, `SERVICES.maxDistance`; NPC'yi taşırsan `layout-v1.json`'daki noktasını da taşı). İç mekan görseli yok: client odayı çarpışma verisinden kodla boyar (en üstteki tümü dolu sıralar arka duvar, dolu çerçeve yan ve ön duvar, ön duvardaki açıklık paspaslı giriş, içerideki diğer dolu tile'lar tezgah). Yeni bir mekan eklerken `client/Assets/Scripts/World/Venues.cs`'e görünümünü (renkler, ışık, müzik notaları, binanın çizili kapısının ölçüsü) ve dil dosyalarına `area.<id>` adını ekle; eklemezsen sade bir oda olarak çıkar ve `ClientChecks` adı eksik diye uyarır.

**Zemin nasıl çizilir:** `tools/pixel-art/ground.py` karoları; köşe tabanlı yumuşak geçişler. Her suyun çevresinde dar bir kum şeridi olur (şeridin suya bakan yarısı yürünmez tile'ın içindedir). Toprak-taş ve toprak-kum için geçiş karosu yok: yolun yanında kum çime, taş yolun yanında toprak taşa döner, bu yüzden o birleşimlerde kenar düzdür.

**Görüntü (Unity, Play'e girmeden):** `CollectionGame > Map > Capture Shots` ya da proje kopyasında batchmode ile (`-nographics` olmadan):

```bash
Unity -batchmode -quit -projectPath <kopya> -executeMethod CollectionGame.EditorTools.MapShot.Capture -mapShotOut <klasör>
```

Bütün haritayı, yakın kesitleri ve yürünemeyen tile'ları kırmızı gösteren görüntüleri yazar (varsayılan klasör `ui-shots/map`). Her mekan için de: NPC'leriyle oda (`map-room-<id>`), kapı noktaları işaretli ve kapı açık hali (`-doors`; mavi dış, sarı iç nokta), çarpışma (`-collision`) ve dışarıdaki kapı (`map-door-<kapı>`, animasyon binanın çizili kapısına oturuyor mu). Dış görüntülerde NPC ve oyuncu yoktur. Bugünkü hali: `docs/gorsel/harita-v1-unity.png`, kapılar ve odalar `docs/gorsel/harita-v1-mekanlar.png`.

**Client kontrolleri:** kapı, alan, kamera sınırı ve kapıdan geçiş akışı sahnesiz mantıktır (`Areas.cs`, `DoorFlow.cs`); aynı komut sunucunun yer şartı hatalarının (`NOT_AT_*`) Türkçe ve İngilizce metni olduğuna da bakar. Değiştirince kopya projede çalıştır; hata varsa çıkış kodu 1:

```bash
Unity -batchmode -nographics -quit -projectPath <kopya> -executeMethod CollectionGame.EditorTools.ClientChecks.Run -logFile -
```

| Alan | Ne |
|---|---|
| `water_shapes` | Suyun biçimi: `ellipse [cx, cy, rx, ry]`, `rect [x, y, w, h]`, `polygon [[x, y]...]` ya da `line` + `width` (dere). Merkezi biçimin içinde olan tile sudur |
| `decks` | Suyun üstünde yürünen yerler: iskele, platform, köprü. Sadece `rect`: client tahtaları dikdörtgenin tamamına döşer |
| `ground` | Sadece çizim: `sand` alanı (plaj); `roads` ile aynı biçimler |
| `waters` | İsimli su dikdörtgenleri, `lake.json`'a aynen geçer. Çakışırsa **ilk yazılan** kazanır; bu yüzden gölün içindeki `iskele` ve `derin_platform` üstte, `buyuk_gol` sonda |
| `pieces` | Yerleşen görseller: `art`, ayak noktası `x`, `y` ve isteğe bağlı `block [[dx, dy, w, h]]` (ayağa göre, tam tile'a denk gelmeli). Binayı taşıyınca engeli de taşınır |
| `blocked` | Görsele bağlı olmayan engel dikdörtgenleri |
| `outdoor` | Dış alanın boyutu `{w, h}`; `(0, 0)`'dan başlar |
| `interiors` | Odalar: `id`, `x`, `y`, `w`, `h` (`lake.json`'a bunlar geçer) ve betiğin okuduğu `back_wall` (arka duvarın kaç sıra olduğu), `entrance [dx, genişlik]` (ön duvardaki açıklık), `floor` (zemin türü), `blocked` (tezgah gibi mobilya, odaya göre). Yan duvarlar ve ön duvar birer tile'dır; alanların dışındaki her tile kendiliğinden engel olur |
| `doors` | Kapı çiftleri, `lake.json`'a aynen geçer (`protokol/dunya.md`). `outside` noktası binanın engelsiz bırakılan kapı sütununun hemen önündedir; binayı taşırsan bunu da taşı |
| `roads` | Sadece çizim (çarpışma değil): `stone`, `dirt`, `path`; `line` + `width` ya da `rect` |
| `spawn`, `points`, `seats` | `lake.json`'a aynen geçer |

Betik şu hatalarda durur: engel suyun, köprünün ya da başka bir engelin üstünde; `spawn`'dan yürüyerek (kapılardan geçerek) ulaşılamayan nokta, oturma yeri ya da kapı noktası; dış alanla çakışan oda; odadan taşan mobilya; alanların dışında su; ortası kesilen yol; isimsiz su; yürünebilen hiçbir yerden balık tutulamayan su.

Bantlar (kıyı / orta / derin) dosyada yoktur, sunucu karaya uzaklıktan hesaplar; bir suyun derin olup olmaması **genişliğine** bağlıdır. `server/test/mapFile.test.ts` her suyun bantlarını tasarıma göre kontrol eder.

## Harita önizlemesi (Unity'siz PNG)

Bugünkü görüntü: `docs/gorsel/harita-v1-onizleme.png` (harita değişince yeniden üret).

Haritayı Unity açmadan görmek için. Harita değiştiren her PR'da önizlemeye bakılır.

```bash
pip3 install -r tools/mapgen/requirements.txt   # bir kez (Pillow)
python3 tools/mapgen/preview.py out.png         # content/maps/lake.json -> out.png
python3 tools/mapgen/test_preview.py            # aracın testi
```

| Seçenek | Ne yapar |
|---|---|
| `--map <dosya>` | Başka bir harita dosyası çizer (varsayılan `content/maps/lake.json`) |
| `--scale <n>` | Tile başına piksel (varsayılan 12) |
| `--regions <dosya>` | Bölge etiketleri (varsayılan `tools/mapgen/regions.json`) |
| `--layout <dosya>` | Yol, köprü ve parçaların okunacağı yerleşim (varsayılan `content/maps/layout-v1.json`) |

Neyin nereden geldiği:

- **`lake.json`:** su, engel, spawn, noktalar, oturma yerleri ve isimli su çerçeveleri.
- **`layout-v1.json`:** yollar, kum, iskele ve köprüler, yerleşik parçalar. Yerleşimin `id`, `width`, `height` değeri haritayla uyuşmalı. Parçanın çerçevesi görselinin boyutudur (alt orta = ayak noktası, 32 px = 1 tile), engel değildir. Parça adları üst üste binmesin diye kaydırılır, kayan ad ayak noktasına ince çizgiyle bağlanır.
- Yerleşim haritaya uymuyorsa (başka boyutta harita) yol, kum ve parçalar çizilmez.
- **`regions.json`:** bölge adları (harita dosyasında bölge alanı yok). Dosyadaki `id`, `width`, `height` haritayla uyuşmazsa etiketler uyarıyla atlanır; haritayı değiştirince burayı da güncelle.

## Haritayı değiştirince güncellenecekler

Sunucu banka ve pazar yerini haritadaki `bank` ve `market` noktalarından okur. Şunlar ise koordinatlara elle bağlıdır:

- `server/test/` (`mapFile`, `map`, `water`, `fishing`, `social`, `catalog`, `energy-save`, `diamond`: iskele, göl ve banka koordinatları).
- `server/scripts/smoke-test.mjs` (iskeleye, bankaya ve pazara yürüyüş yolları, atış noktaları).
- `client/Assets/Scripts/Dev/Autopilot.cs` (iskele, banka ve kafe yürüyüş yolları).
- `client/Assets/Resources/Npcs.json` (NPC yerleri).
- `client/Assets/Scripts/World/LakeMap.cs` `Fountain` (prefab oluşturucu kullanır).
- `tools/mapgen/regions.json` (önizlemedeki bölge adları).
- `docs/tasarim/21-harita-v1.md`.
