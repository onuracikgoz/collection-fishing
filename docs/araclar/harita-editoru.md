# Harita Editörü (Unity Tilemap)

Haritayı Unity'de sürükle-bırak ve fırçayla çizersin. Çizdiğin harita oyunun haritası olur; sunucunun bildiği çarpışma ve su da tek tıkla aynı haritadan üretilir (kural 1: sunucu otorite, ikisi aynı olmalı).

> Durum: bulutta yazıldı, Unity editöründe henüz denenmedi. İlk denemede bir menü ya da pencere beklediğin gibi çıkmazsa Console'daki hatayı yaz, düzeltilir.

## Parçalar

| Ne | Nerede |
|---|---|
| Harita prefab'ı (çizdiğin şey) | `client/Assets/Resources/Map/Lake.prefab` |
| Menü | `CollectionGame > Map` (`Assets/Editor/MapAuthoring.cs`) |
| Oyunda gösterim | `MapView` prefab'ı yükler. Prefab yoksa eski kodla çizilen test haritası çıkar |
| Çarpışma (sunucu) | `server/src/data/lake-map.ts` (**Export yazar, elle düzenleme**) |
| Çarpışma (client) | `client/Assets/Scripts/World/LakeMapData.cs` (**Export yazar**) |
| Tile / işaretçi dosyaları | `client/Assets/Map/` |

Harita **128 × 96 tile**. Unity'de koordinatlar: x sağa 0..127, y aşağıya doğru **-1..-96** (sunucudaki "satır 0 kuzey" = Unity'de y -1). Scene penceresinde sarı çerçeve haritanın sınırıdır.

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

Gemini harita görselleri (değirmen, çeşme, banka, evler, ağaçlar, süsler; `tools/pixel-art/harita_assets.py`) şimdilik sadece kodla çizilen haritada çıkar (`MapView.MapArt`, ayak noktası alt orta). Prefab'a geçerken her birini `Objects` altına koy (pivot: x 0.5, y 0), `Map Object` ekle; `LakeMapData.Blocked`'daki satırlarını `Blocked` olarak boya.

Kısa yol: Project'te bir veya birkaç .png seç, `CollectionGame > Map > Slice Selected Textures (32x32)` ile sheet'i tile parçalarına böl.

## Kaydet ve sunucuya ver

1. Prefab modundan çık (sol üst ok). Kayıt otomatik; kaydetmezse `Ctrl/Cmd+S`.
2. **`CollectionGame > Map > Export (server + client)`**. Sunucu ve client dosyaları yazılır. `Spawn` suyun ya da engelin üstündeyse hata verir.
3. Sunucuyu yeniden başlat: `docker compose up -d --force-recreate server-build nakama`.
4. Play. Prefab'ı boyayıp Export etmezsen Console'da "markers changed after the last export" uyarısı çıkar, yürürken sunucu seni geri çeker.
5. Commit: `Lake.prefab`, `Assets/Map/`, `LakeMapData.cs`, `server/src/data/lake-map.ts` ve `.meta` dosyaları.

## Harita v1 yerleşimi (`lake.json` üretilir)

`content/maps/lake.json` elle düzenlenmez. Yerleşim `content/maps/layout-v1.json`'dadır; betik onu tile'lara çevirir:

```bash
python3 tools/mapgen/build.py          # layout-v1.json -> lake.json
python3 tools/mapgen/build.py --check  # lake.json güncel mi
python3 tools/mapgen/test_build.py     # betiğin testi (lake.json güncelliği dahil)
cd server && npm test                  # sunucunun harita kontrolü ve suların bantları
```

> **Client henüz eski haritada (T15'e kadar).** `LakeMapData.cs` ve `MapView.cs` 128 × 96'lık eski haritayı tutuyor; yeni `lake.json` ile oyunda sunucu yürüyüşü sürekli geri çeker. Yukarıdaki Unity **Export**'unu da bu arada çalıştırma (`server/src/data/lake-map.ts`'in üstüne yazar).

| Alan | Ne |
|---|---|
| `water_shapes` | Suyun biçimi: `ellipse [cx, cy, rx, ry]`, `rect [x, y, w, h]`, `polygon [[x, y]...]` ya da `line` + `width` (dere). Merkezi biçimin içinde olan tile sudur |
| `decks` | Suyun üstünde yürünen yerler: iskele, platform, köprü (aynı biçimler) |
| `waters` | İsimli su dikdörtgenleri, `lake.json`'a aynen geçer. Çakışırsa **ilk yazılan** kazanır; bu yüzden gölün içindeki `iskele` ve `derin_platform` üstte, `buyuk_gol` sonda |
| `pieces` | Yerleşen görseller: `art`, ayak noktası `x`, `y` ve isteğe bağlı `block [[dx, dy, w, h]]` (ayağa göre, tam tile'a denk gelmeli). Binayı taşıyınca engeli de taşınır |
| `blocked` | Görsele bağlı olmayan engel dikdörtgenleri |
| `roads` | Sadece çizim (çarpışma değil): `stone`, `dirt`, `path`; `line` + `width` ya da `rect` |
| `spawn`, `points`, `seats` | `lake.json`'a aynen geçer |

Betik şu hatalarda durur: engel suyun, köprünün ya da başka bir engelin üstünde; `spawn`'dan yürünerek ulaşılamayan nokta ya da oturma yeri; ortası kesilen yol; isimsiz su; yürünebilen hiçbir yerden balık tutulamayan su.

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
| `--no-code` | C# kaynaklarını hiç okumaz; yerleşimi uymayan harita yalnız kendi verisiyle çizilir |

Neyin nereden geldiği:

- **`lake.json`:** su, engel, spawn, noktalar, oturma yerleri ve isimli su çerçeveleri.
- **`layout-v1.json`:** yollar, iskele ve köprüler, yerleşik parçalar. Yerleşimin `id`, `width`, `height` değeri haritayla uyuşmalı. Parçanın çerçevesi görselinin boyutudur (alt orta = ayak noktası, 32 px = 1 tile), engel değildir. Parça adları üst üste binmesin diye kaydırılır, kayan ad ayak noktasına ince çizgiyle bağlanır.
- **C# kaynakları (yedek):** yerleşim haritaya uymuyorsa (eski harita) yollar ve parçalar `MapView.cs`'ten, iskele `LakeMap.cs`'ten regex ile okunur.
- **`regions.json`:** bölge adları (harita dosyasında bölge alanı yok). Dosyadaki `id`, `width`, `height` haritayla uyuşmazsa etiketler uyarıyla atlanır; haritayı değiştirince burayı da güncelle.

## Haritayı değiştirince güncellenecekler

Sunucu banka ve pazar yerini haritadaki `bank` ve `market` noktalarından okur. Şunlar ise koordinatlara elle bağlıdır:

- `server/test/` (`mapFile`, `map`, `water`, `fishing`, `social`, `catalog`, `energy-save`, `diamond`: iskele, göl ve banka koordinatları).
- `server/scripts/smoke-test.mjs` (iskeleye, bankaya ve pazara yürüyüş yolları, atış noktaları).
- `client/Assets/Scripts/Dev/Autopilot.cs` (iskele ucu).
- `tools/mapgen/regions.json` (önizlemedeki bölge adları).
- `docs/tasarim/21-harita-v1.md`.
