using System;
using CollectionGame.Net;
using CollectionGame.World;
using UnityEditor;
using UnityEngine;

namespace CollectionGame.EditorTools
{
    /// <summary>
    /// Checks of the client's scene-free logic against the real map data: doors, areas, the camera
    /// clamp and the door flow. There are no play-mode tests, so run this after changing them
    /// (also on a copy of the project):
    ///   Unity -batchmode -nographics -projectPath client -executeMethod CollectionGame.EditorTools.ClientChecks.Run -quit -logFile -
    /// Exit code 1 and "[ClientChecks] FAILED" if anything is wrong.
    /// </summary>
    public static class ClientChecks
    {
        static int failures, count;

        [MenuItem("CollectionGame/Run Client Checks")]
        public static void Run()
        {
            failures = count = 0;
            try
            {
                DoorsOnTheMap();
                CameraClamp();
                Zoom();
                Flow();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                failures++;
            }
            Debug.Log(failures == 0 ? $"[ClientChecks] {count} checks passed" : $"[ClientChecks] FAILED: {failures} of {count}");
            if (failures > 0 && Application.isBatchMode) EditorApplication.Exit(1);
        }

        static void Check(bool ok, string what)
        {
            count++;
            if (ok) return;
            failures++;
            Debug.LogError("[ClientChecks] " + what);
        }

        static void DoorsOnTheMap()
        {
            Check(Areas.At(LakeMap.Spawn) == Areas.Outdoors, "the spawn is outdoors");
            Check(LakeMap.Doors.Length > 0, "the map has doors");
            foreach (var d in LakeMap.Doors)
            {
                Check(Areas.At(d.outside) == Areas.Outdoors && LakeMap.IsWalkable(d.outside), d.id + ": outside point");
                Check(Areas.At(d.inside) == d.interiorId && LakeMap.IsWalkable(d.inside), d.id + ": inside point");
                Check(Areas.DoorInReach(d.outside, out var from) && from.DoorId == d.id && from.Entering, d.id + ": E outside enters");
                Check(Areas.DoorInReach(d.inside, out var back) && back.DoorId == d.id && !back.Entering, d.id + ": E inside leaves");
                Check(!Areas.DoorInReach(d.outside + new Vector2(0f, Areas.DoorReach + 0.2f), out var far) || far.DoorId != d.id, d.id + ": out of reach");
                Check(Areas.MainDoor(d.interiorId, out _), d.interiorId + ": has a main door");
                // Walking from one door point to the other is impossible: the areas are walled off.
                Check(!LakeMap.IsPathClear(d.outside, d.inside), d.id + ": no way round the door");
            }
            foreach (var (id, area) in LakeMap.Interiors)
            {
                Check(Areas.Rect(id) == area, id + ": rect");
                var name = Venues.Name(id);
                Check(!string.IsNullOrEmpty(name) && name != "area." + id, id + ": has a name in the language files");
            }
            Check(!Areas.DoorInReach(LakeMap.Spawn, out _), "no door at the spawn");
        }

        static void CameraClamp()
        {
            // Wider than the view: follows the player, stops at the edges.
            Check(Areas.ViewStart(50f, 20f, 0f, 160f) == 40f, "view follows the player");
            Check(Areas.ViewStart(3f, 20f, 0f, 160f) == 0f, "view stops at the near edge");
            Check(Areas.ViewStart(158f, 20f, 0f, 160f) == 140f, "view stops at the far edge: nothing beyond the outdoor area shows");
            // Smaller than the view: the area is centred wherever the player stands.
            Check(Areas.ViewStart(201f, 40f, 200f, 22f) == 191f && Areas.ViewStart(220f, 40f, 200f, 22f) == 191f, "a small room stays centred");
        }

        static void Zoom()
        {
            // Default: the whole zoom nearest to about 24 tiles of height.
            Check(CameraZoom.Default(1366, 768) == 1 && CameraZoom.Default(1920, 1080) == 1, "zoom 1 up to 1080p");
            Check(CameraZoom.Default(2560, 1440) == 2 && CameraZoom.Default(3840, 2160) == 3, "larger screens zoom in");
            // No screen and no wheel choice shows more to a side than the server sends.
            foreach (var (w, h) in new[] { (800, 600), (1366, 768), (1920, 1080), (2048, 1152), (2560, 1080), (2560, 1440), (3024, 1964), (3440, 1440), (3840, 2160), (5120, 1440) })
                for (var step = -5; step <= 5; step++)
                {
                    var zoom = CameraZoom.For(w, h, step);
                    Check(zoom >= 1 && w / (2f * CameraZoom.PixelsPerTile * zoom) <= CameraZoom.MaxHalfWidth, $"{w}x{h} step {step}: inside the view radius");
                }
            Check(CameraZoom.For(1920, 1080, 1) == 2 && CameraZoom.For(1920, 1080, 2) == 3 && CameraZoom.For(1920, 1080, 9) == 3, "three levels at 1080p");
            Check(CameraZoom.For(1920, 1080, -1) == 1, "nothing farther than the farthest");
            Check(CameraZoom.For(3840, 2160, -1) == 2 && CameraZoom.For(3840, 2160, -2) == 2, "4K stops at zoom 2");
        }

        static void Flow()
        {
            var d = LakeMap.Doors[0];
            Areas.DoorInReach(d.outside, out var side);
            var flow = new DoorFlow();
            Check(!flow.Busy && flow.Request(side), "a request starts");
            Check(flow.Frozen && !flow.Request(side), "frozen, and no second request");
            Check(!flow.TrySend(false, 0f, out _, out _), "waits for the last MOVE");
            Check(flow.TrySend(true, 10f, out var op, out var msg) && op == OpCode.EnterDoor && msg.doorId == d.id, "sends ENTER_DOOR");
            Check(!flow.TrySend(true, 10f, out _, out _), "sends once");
            Check(flow.Tick(0.1f, 10.1f) == null && flow.Fade == 0f, "no blackout before the answer");

            var yes = new DoorResultMsg { doorId = d.id, ok = true, interiorId = d.interiorId, x = d.inside.x, y = d.inside.y, dir = Dir.Up };
            Check(flow.OnResult(yes) == null, "accepted");
            Check(flow.Tick(DoorFlow.FadeOutSeconds * 0.5f, 10.2f) == null && flow.Frozen, "still fading out");
            var applied = flow.Tick(DoorFlow.FadeOutSeconds, 10.3f);
            Check(applied == yes && flow.Fade == 1f && !flow.Frozen, "the result is applied when black, then walking is free");
            Check(flow.Tick(DoorFlow.FadeInSeconds + 0.01f, 10.6f) == null && flow.Fade == 0f && !flow.Busy, "fades back in");

            flow.Request(side);
            flow.TrySend(true, 20f, out _, out _);
            Check(flow.OnResult(new DoorResultMsg { doorId = d.id, ok = false, reason = "FULL" }) == "FULL" && !flow.Busy && flow.Fade == 0f, "a refusal ends it without a blackout");

            flow.Request(side);
            flow.TrySend(true, 30f, out _, out _);
            flow.Tick(0f, 30f + DoorFlow.AnswerTimeout - 0.1f);
            Check(flow.Frozen, "waits up to the timeout");
            flow.Tick(0f, 30f + DoorFlow.AnswerTimeout);
            Check(!flow.Busy, "gives up after the timeout");
            // A late yes still counts: the server has moved us.
            flow.OnResult(yes);
            Check(flow.Tick(1f, 40f) == yes, "a late answer is applied");

            var leave = new DoorFlow();
            Areas.DoorInReach(d.inside, out var inner);
            leave.Request(inner);
            Check(leave.TrySend(true, 0f, out var exit, out _) && exit == OpCode.ExitDoor, "sends EXIT_DOOR from inside");
        }
    }
}
