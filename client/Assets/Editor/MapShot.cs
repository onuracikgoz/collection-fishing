using System;
using System.IO;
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
    /// Writes the whole map, the same with unwalkable tiles tinted red, and close-ups at game scale.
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

            var overlay = CollisionOverlay();
            Shot(cam, whole, OverviewPixelsPerTile, Path.Combine(outDir, "map-collision.png"));
            Shot(cam, CloseUps[0].area, CloseUpPixelsPerTile, Path.Combine(outDir, "map-plaza-collision.png"));

            UnityEngine.Object.DestroyImmediate(overlay);
            Debug.Log($"[MapShot] {LakeMap.Width}x{LakeMap.Height}, {LakeMap.Pieces.Length} pieces, {MapView.Seats.Count} seats -> {outDir}");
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

        static void Shot(Camera cam, RectInt area, int pixelsPerTile, string path)
        {
            var rt = new RenderTexture(area.width * pixelsPerTile, area.height * pixelsPerTile, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.orthographicSize = area.height / 2f;
            cam.aspect = area.width / (float)area.height;
            cam.transform.position = Coords.ToUnity(new Vector2(area.x + area.width / 2f, area.y + area.height / 2f), -10f);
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
