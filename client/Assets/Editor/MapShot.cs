using System;
using System.IO;
using System.Linq;
using CollectionGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CollectionGame.EditorTools
{
    /// <summary>
    /// Pictures of the map as the game draws it, without Play mode (also from batchmode on a copy of
    /// the project; needs graphics, so no -nographics):
    ///   Unity -batchmode -projectPath client -executeMethod CollectionGame.EditorTools.MapShot.Capture -quit
    ///   optional: -mapShotOut &lt;folder&gt; (default ../ui-shots/map)
    /// Writes the whole map, the same with unwalkable tiles tinted red, and close-ups at game scale;
    /// for every venue a close-up with its NPCs, and one with the door points and map points marked
    /// and each door drawn as its animation looks when open. Also each outdoor door like that.
    /// </summary>
    public static class MapShot
    {
        const int OverviewPixelsPerTile = 16;
        const int CloseUpPixelsPerTile = 32; // one art pixel = one picture pixel

        // Close-ups: name and the area in server tiles (x, y of the north-west corner, width, height).
        static readonly (string name, RectInt area)[] CloseUps =
        {
            ("plaza", new RectInt(60, 36, 44, 44)),
            ("harbour-lake", new RectInt(88, 36, 44, 30)),
            ("village", new RectInt(24, 74, 44, 28)),
            ("forest-creek", new RectInt(56, 2, 48, 36)),
            ("south-east", new RectInt(100, 72, 60, 48)),
            ("north-east", new RectInt(116, 0, 44, 30)),
        };

        [MenuItem("CollectionGame/Map/Capture Shots")]
        static void CaptureFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Run(Path.GetFullPath("../ui-shots/map"));
        }

        public static void Capture()
        {
            try
            {
                Run(Path.GetFullPath(Arg("-mapShotOut") ?? "../ui-shots/map"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var view = new GameObject("Map").AddComponent<MapView>();
            view.Build();

            var camGo = new GameObject("ShotCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.magenta; // shows through any tile left unpainted

            var whole = new RectInt(0, 0, LakeMap.Width, LakeMap.Height);
            Shot(cam, whole, OverviewPixelsPerTile, Path.Combine(outDir, "map.png"));
            foreach (var (name, area) in CloseUps)
                Shot(cam, area, CloseUpPixelsPerTile, Path.Combine(outDir, "map-" + name + ".png"));

            // The venues as the player sees them: the room, its light and the people who work there.
            var npcs = new NpcController(view.transform);
            foreach (var (w, h) in new[] { (1366, 768), (1920, 1080) })
                GameView(cam, w, h, Path.Combine(outDir, $"map-view-{w}x{h}.png"));
            cam.backgroundColor = MapView.VoidColor; // as in the game: around a room it is dark
            foreach (var (id, area) in LakeMap.Interiors)
                Shot(cam, Around(area), CloseUpPixelsPerTile, Path.Combine(outDir, "map-room-" + id + ".png"));

            // The same with the doors: markers on both points (cyan: outside, yellow: inside) and the doors open.
            var marks = new GameObject("DoorMarks");
            foreach (var side in Areas.Sides)
            {
                DoorEffect.Play(marks.transform, side).Pose(1f);
                Mark(marks.transform, side.Point, side.Entering ? Color.cyan : Color.yellow);
            }
            foreach (var (id, area) in LakeMap.Interiors)
                Shot(cam, Around(area), CloseUpPixelsPerTile, Path.Combine(outDir, "map-room-" + id + "-doors.png"));
            foreach (var d in LakeMap.Doors)
                Shot(cam, new RectInt(Mathf.RoundToInt(d.outside.x) - 8, Mathf.RoundToInt(d.outside.y) - 7, 16, 10), CloseUpPixelsPerTile, Path.Combine(outDir, "map-door-" + d.id + ".png"));
            UnityEngine.Object.DestroyImmediate(marks);
            npcs.Views.ToList().ForEach(v => UnityEngine.Object.DestroyImmediate(v.gameObject));

            cam.backgroundColor = Color.magenta;
            var overlay = CollisionOverlay();
            foreach (var (id, area) in LakeMap.Interiors)
                Shot(cam, Around(area), CloseUpPixelsPerTile, Path.Combine(outDir, "map-room-" + id + "-collision.png"));
            Shot(cam, whole, OverviewPixelsPerTile, Path.Combine(outDir, "map-collision.png"));
            Shot(cam, CloseUps[0].area, CloseUpPixelsPerTile, Path.Combine(outDir, "map-plaza-collision.png"));

            UnityEngine.Object.DestroyImmediate(overlay);
            Debug.Log($"[MapShot] {LakeMap.Width}x{LakeMap.Height}, {LakeMap.Pieces.Length} pieces, {MapView.Seats.Count} seats -> {outDir}");
        }

        /// <summary>A room with two tiles of what surrounds it.</summary>
        static RectInt Around(RectInt area) => new RectInt(area.x - 2, area.y - 2, area.width + 4, area.height + 4);

        static void Mark(Transform parent, Vector2 point, Color colour)
        {
            var go = new GameObject("Mark");
            go.transform.SetParent(parent, false);
            go.transform.position = Coords.ToUnity(point);
            go.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            go.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = DoorEffect.Pixel;
            sr.color = colour;
            sr.sortingOrder = MapLayout.AboveOrder + 2;
        }

        static GameObject CollisionOverlay()
        {
            var tex = new Texture2D(LakeMap.Width, LakeMap.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[LakeMap.Width * LakeMap.Height];
            for (var y = 0; y < LakeMap.Height; y++)
            for (var x = 0; x < LakeMap.Width; x++)
                // Texture rows grow up, server y grows down.
                pixels[(LakeMap.Height - 1 - y) * LakeMap.Width + x] =
                    LakeMap.IsBlockedTile(x, y) ? new Color32(230, 40, 40, 120) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(pixels);
            tex.Apply();
            var go = new GameObject("Collision");
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 1f);
            sr.sortingOrder = MapLayout.AboveOrder + 1;
            return go;
        }

        /// <summary>What a screen of this size shows at the default zoom to a player at the spawn (map and NPCs, no HUD).</summary>
        static void GameView(Camera cam, int width, int height, string path)
        {
            var tile = CameraZoom.PixelsPerTile * CameraZoom.Default(width, height);
            var size = new Vector2(width / (float)tile, height / (float)tile);
            var area = Areas.Rect(Areas.Outdoors);
            var x = Areas.ViewStart(LakeMap.Spawn.x, size.x, area.x, area.width);
            var y = Areas.ViewStart(LakeMap.Spawn.y, size.y, area.y, area.height);
            // Whole screen pixels, as the game camera snaps to them.
            var centre = new Vector2(Mathf.Round(x * tile) / tile, Mathf.Round(y * tile) / tile) + size / 2f;
            Render(cam, width, height, size.y, centre, path);
        }

        static void Shot(Camera cam, RectInt area, int pixelsPerTile, string path) =>
            Render(cam, area.width * pixelsPerTile, area.height * pixelsPerTile, area.height,
                new Vector2(area.x + area.width / 2f, area.y + area.height / 2f), path);

        /// <summary>A picture of <paramref name="tilesHigh"/> tiles of height around a point in server tiles.</summary>
        static void Render(Camera cam, int width, int height, float tilesHigh, Vector2 centre, string path)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.orthographicSize = tilesHigh / 2f;
            cam.aspect = width / (float)height;
            cam.transform.position = Coords.ToUnity(centre, -10f);
            cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            rt.Release();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
