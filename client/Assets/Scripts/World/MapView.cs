using CollectionGame.Art;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace CollectionGame.World
{
    /// <summary>
    /// Draws the map from the generated data in <see cref="LakeMap"/> (LakeMapDrawing.cs, written by
    /// tools/mapgen/build.py from content/maps/layout-v1.json): ground tiles with soft edges between
    /// grass, sand, water, dirt and stone, planks over water, and the placed art. That is only used
    /// until a map prefab exists (Assets/Resources/Map/Lake.prefab, built and painted with the map
    /// editor, docs/araclar/harita-editoru.md); then the game shows the prefab instead.
    /// </summary>
    public class MapView : MonoBehaviour
    {
        public const int GroundOrder = MapLayout.GroundOrder;
        public const int OverlayOrder = MapLayout.DetailOrder;

        const string Bridge = "Structure/Bridges/Wood Bridge A - No Rails.png";
        const int T = 32;

        void Start() => Build();

        public void Build()
        {
            var prefab = MapLayout.Load();
            if (prefab != null)
            {
                BuildFromPrefab(prefab);
                return;
            }
            BuildFromCode();
        }

        void BuildFromPrefab(GameObject prefab)
        {
            var map = Instantiate(prefab, transform);
            map.name = "Map";
            // The markers are for the editor and the server's collision; players do not see them.
            foreach (var marker in new[] { MapLayout.Water, MapLayout.Blocked })
            {
                var layer = map.transform.Find(marker);
                if (layer == null) continue;
                var renderer = layer.GetComponent<TilemapRenderer>();
                if (renderer != null) renderer.enabled = false;
            }
            var spawn = map.transform.Find(MapLayout.Spawn);
            if (spawn != null)
            {
                var r = spawn.GetComponent<Renderer>();
                if (r != null) r.enabled = false;
            }
            var guide = map.GetComponent<MapGuide>();
            if (guide != null) Destroy(guide);

            // Collision comes from LakeMapData.cs (written by the editor's Export), the same numbers
            // the server uses. A mismatch means the prefab was painted after the last export.
            var hash = MapLayout.MarkerHash(map);
            if (LakeMap.MarkerHash != 0 && hash != LakeMap.MarkerHash)
                Debug.LogWarning("[Map] The map prefab's Water / Blocked / Spawn markers changed after the last export. Run CollectionGame > Map > Export, then restart the server, or walking will be corrected by the server.");
            else if (LakeMap.MarkerHash == 0)
                Debug.LogWarning("[Map] The map prefab has not been exported yet (CollectionGame > Map > Export): collision still comes from content/maps/lake.json.");
        }

        void BuildFromCode()
        {
            var grid = new GameObject("Grid", typeof(Grid));
            grid.transform.SetParent(transform, false);

            var ground = NewLayer(grid.transform, "Ground", GroundOrder);
            var planks = NewLayer(grid.transform, "Planks", OverlayOrder);

            var vertices = GroundVertices();
            var positions = new Vector3Int[LakeMap.Width * LakeMap.Height];
            var tiles = new TileBase[positions.Length];
            var i = 0;
            for (var row = 0; row < LakeMap.Height; row++)
            for (var col = 0; col < LakeMap.Width; col++, i++)
            {
                positions[i] = Coords.Cell(col, row);
                tiles[i] = GroundTile(vertices, col, row, Hash(col, row));
            }
            ground.SetTiles(positions, tiles);

            foreach (var deck in LakeMap.Planks)
                for (var row = deck.yMin; row < deck.yMax; row++)
                for (var col = deck.xMin; col < deck.xMax; col++)
                    planks.SetTile(Coords.Cell(col, row), PlankTile(deck, col, row));

            BuildDecor();
        }

        // ---------- Ground: our own tiles (tools/pixel-art/ground.py), corner-based transitions ----------
        const string GroundBase = "custom/Ground/zemin-cesitler.png"; // 8 variants per row: grass, dirt, snow, sand, water, pave
        enum Mat : byte { Grass, Sand, Water, Dirt, Stone }

        // A transition sheet per pair that has one: 16 corner pieces x 3 variants. A corner's bit is 1 for `One`.
        static readonly (Mat One, Mat Zero, string sheet)[] Edges =
        {
            (Mat.Dirt, Mat.Grass, "custom/Ground/cimen-toprak-gecis-16.png"),
            (Mat.Stone, Mat.Grass, "custom/Ground/tas-cimen-gecis-16.png"),
            (Mat.Grass, Mat.Sand, "custom/Ground/kum-cimen-gecis-16.png"),
            (Mat.Water, Mat.Sand, "custom/Ground/kum-su-gecis-16.png"),
            (Mat.Sand, Mat.Stone, "custom/Ground/tas-kum-gecis-16.png"),
        };

        static char GroundAt(int col, int row) =>
            LakeMap.Ground[Mathf.Clamp(row, 0, LakeMap.Height - 1)][Mathf.Clamp(col, 0, LakeMap.Width - 1)];

        static Mat MatOf(char c) => c switch
        {
            'N' => Mat.Sand,
            'D' => Mat.Dirt,
            'S' => Mat.Stone,
            '~' => Mat.Water,
            _ => Mat.Grass,
        };

        /// <summary>
        /// The material at every tile corner. A corner is water only if all four tiles around it are, so
        /// the shore falls inside the water tiles; a corner touching water is sand, which gives every
        /// shore a narrow beach. Otherwise the highest of stone, dirt, sand and grass around it wins,
        /// so roads get soft edges in the grass beside them.
        /// </summary>
        static Mat[,] GroundVertices()
        {
            var v = new Mat[LakeMap.Width + 1, LakeMap.Height + 1];
            var around = new Mat[4];
            for (var vy = 0; vy <= LakeMap.Height; vy++)
            for (var vx = 0; vx <= LakeMap.Width; vx++)
            {
                around[0] = MatOf(GroundAt(vx - 1, vy - 1));
                around[1] = MatOf(GroundAt(vx, vy - 1));
                around[2] = MatOf(GroundAt(vx - 1, vy));
                around[3] = MatOf(GroundAt(vx, vy));
                var water = 0;
                var best = Mat.Grass;
                foreach (var m in around)
                {
                    if (m == Mat.Water) water++;
                    else if (Rank(m) > Rank(best)) best = m;
                }
                v[vx, vy] = water == 4 ? Mat.Water : water > 0 ? Mat.Sand : best;
            }
            return v;
        }

        static int Rank(Mat m) => m == Mat.Stone ? 3 : m == Mat.Dirt ? 2 : m == Mat.Sand ? 1 : 0;

        static int BaseRow(Mat m) => m switch
        {
            Mat.Dirt => 1,
            Mat.Sand => 3,
            Mat.Water => 4,
            Mat.Stone => 5,
            _ => 0,
        };

        Tile GroundTile(Mat[,] v, int col, int row, int h)
        {
            Mat nw = v[col, row], ne = v[col + 1, row], sw = v[col, row + 1], se = v[col + 1, row + 1];
            if (nw == ne && nw == sw && nw == se) return CachedTile(GroundBase, h % 8, BaseRow(nw));
            var edge = EdgeTile(nw, ne, sw, se, h);
            if (edge != null) return edge;
            // Three materials, or a pair without a sheet. A road beside a beach drops the sand for grass,
            // a paved road swallows the dirt; both then usually have a soft edge sheet.
            bool Has(Mat m) => nw == m || ne == m || sw == m || se == m;
            var hasDirt = Has(Mat.Dirt);
            var hasStone = Has(Mat.Stone);
            Mat Simple(Mat m) => m == Mat.Sand && hasDirt ? Mat.Grass : m == Mat.Dirt && hasStone ? Mat.Stone : m;
            Mat a = Simple(nw), b = Simple(ne), c = Simple(sw), d = Simple(se);
            if (a == b && a == c && a == d) return CachedTile(GroundBase, h % 8, BaseRow(a));
            return EdgeTile(a, b, c, d, h) ?? CachedTile(GroundBase, h % 8, BaseRow(MatOf(GroundAt(col, row))));
        }

        /// <summary>The transition piece for four corners of exactly one pair that has a sheet, or null.</summary>
        Tile EdgeTile(Mat nw, Mat ne, Mat sw, Mat se, int h)
        {
            foreach (var (one, zero, sheet) in Edges)
            {
                bool Fits(Mat m) => m == one || m == zero;
                if (!Fits(nw) || !Fits(ne) || !Fits(sw) || !Fits(se)) continue;
                int Bit(Mat m) => m == one ? 1 : 0;
                var piece = Bit(nw) * 8 + Bit(ne) * 4 + Bit(sw) * 2 + Bit(se);
                return CachedTile(sheet, (h >> 4) % 3 * 4 + piece % 4, piece / 4);
            }
            return null;
        }

        readonly System.Collections.Generic.Dictionary<(string, int, int), Tile> cachedTiles = new();

        Tile CachedTile(string path, int x, int y)
        {
            if (!cachedTiles.TryGetValue((path, x, y), out var tile))
                cachedTiles[(path, x, y)] = tile = NewTile(ArtCatalog.Sprite(path, new RectInt(x * T, y * T, T, T)));
            return tile;
        }

        /// <summary>
        /// Light-wood planks for piers, the platform and bridges. The sheet's two-tile-high deck has an
        /// edge row at the top and the bottom and edge columns left (0) and right (96); which one a tile
        /// gets depends on where it is in its deck.
        /// </summary>
        Tile PlankTile(RectInt deck, int col, int row)
        {
            var x = col == deck.xMin ? 0 : col == deck.xMax - 1 ? 96 : 32;
            var y = row == deck.yMin ? 112 : row == deck.yMax - 1 ? 144 : 128;
            if (!cachedTiles.TryGetValue((Bridge, x, y), out var tile))
                cachedTiles[(Bridge, x, y)] = tile = NewTile(ArtCatalog.Sprite(Bridge, new RectInt(x, y, T, T)));
            return tile;
        }

        // ---------- Map decor: the layout's Gemini art and the café terrace (docs/tasarim/15-gorsel-stil.md) ----------
        // Their solid rows are blocked in content/maps/lake.json (door columns left open).
        const string CafeArt = "Cafe/kafe_gemini";
        const string FishShopArt = "Buildings/balikci_gemini";
        const string Teras = "custom/Cafe/Teras/";

        /// <summary>A chair of content/maps/lake.json `seats` (kafe_1..), drawn here.</summary>
        public sealed class MapSeat
        {
            public string Id;
            public Vector2 Feet;      // chair bottom-centre, server tiles
            public int Row;           // LPC Sitting row (col 2 = chair pose)
            public Vector2 FramePx;   // bottom-centre of the 64 px frame from the chair's bottom-centre, px, +y down
            public int ChairOrder;
            public bool ChairInFront; // sandalye_arka: the backrest hides the sitter
        }
        public static readonly System.Collections.Generic.List<MapSeat> Seats = new();

        public static MapSeat FindSeat(string id) =>
            string.IsNullOrEmpty(id) ? null : Seats.Find(s => s.Id == id);

        /// <summary>A sprite standing on the ground: bottom-centre at <paramref name="feet"/> (pivotY up from the image bottom), sorted by its feet.</summary>
        int PlaceDecor(string path, Vector2 feet, float pivotPx = 0f)
        {
            var tex = ArtCatalog.Texture(path);
            if (tex == null) return 0;
            var go = new GameObject("Decor " + path);
            go.transform.SetParent(transform, false);
            go.transform.position = Coords.ToUnity(feet);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = ArtCatalog.Sprite(path, new RectInt(0, 0, tex.width, tex.height), 0.5f, pivotPx / tex.height);
            sr.sortingOrder = CharacterView.SortingOrderFor(feet.y);
            return sr.sortingOrder;
        }

        /// <summary>A chair of the map file: the picture follows the way the sitter faces (docs/protokol.md "Oturma").</summary>
        void PlaceChair(string id, Vector2 feet, string dir)
        {
            var (name, row, px, front) = dir switch
            {
                "down" => ("sandalye_on", 2, new Vector2(-4, -3), false),
                "up" => ("sandalye_arka", 0, new Vector2(-4, -4), true),
                "right" => ("sandalye_yan_sag", 3, new Vector2(-6, 0), false),
                _ => ("sandalye_yan_sol", 1, Vector2.zero, false),
            };
            var order = PlaceDecor(Teras + name + ".png", feet);
            Seats.Add(new MapSeat { Id = id, Feet = feet, Row = row, FramePx = px, ChairOrder = order, ChairInFront = front });
        }

        void BuildDecor()
        {
            foreach (var (art, x, y) in LakeMap.Pieces)
            {
                var at = new Vector2(x, y);
                // The fishing shop's crates reach the image bottom, its ground line is ~6 px above it.
                PlaceDecor("custom/" + art + ".png", at, art == FishShopArt ? 6f : 0f);
                if (art == CafeArt) BuildTerrace(at);
            }
            Seats.Clear();
            foreach (var (id, x, y, dir) in LakeMap.SeatSpots)
                PlaceChair(id, new Vector2(x, y), dir);
        }

        /// <summary>Tables, parasol and benches in front of the café; the chairs are the map's seats.</summary>
        void BuildTerrace(Vector2 cafe)
        {
            var t = cafe + new Vector2(-3.5f, 3.5f);
            PlaceDecor(Teras + "masa_kare.png", t);
            PlaceDecor(Teras + "semsiye.png", t + new Vector2(4f / 32f, 1f / 32f));
            PlaceDecor(Teras + "masa_yuvarlak.png", cafe + new Vector2(3.5f, 3.5f));
            PlaceDecor(Teras + "bank_on.png", cafe + new Vector2(-1.5f, 6.5f));
            PlaceDecor(Teras + "bank_arka.png", cafe + new Vector2(1.5f, 6.5f));
        }

        static Tilemap NewLayer(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<TilemapRenderer>().sortingOrder = order;
            return go.GetComponent<Tilemap>();
        }

        static Tile NewTile(Sprite sprite)
        {
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;
            tile.colliderType = Tile.ColliderType.None;
            return tile;
        }

        /// <summary>Stable per-tile noise so the grass pattern does not change between runs.</summary>
        static int Hash(int x, int y)
        {
            unchecked
            {
                var h = x * 73856093 ^ y * 19349663;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return h & 0x7fffffff;
            }
        }
    }
}
