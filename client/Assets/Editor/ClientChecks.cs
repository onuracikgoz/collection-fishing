using System;
using CollectionGame.Net;
using CollectionGame.World;
using UnityEditor;
using UnityEngine;

namespace CollectionGame.EditorTools
{
    /// <summary>
    /// Checks of the client's scene-free logic against the real map data: doors, areas, the camera
    /// clamp, the door flow and the texts of the server's place refusals. There are no play-mode tests,
    /// so run this after changing them (also on a copy of the project):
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
                Flow();
                RefusalTexts();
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

        // The server's "not by the NPC" refusals must read as sentences, not as "did not work (CODE)".
        static void RefusalTexts()
        {
            foreach (var code in new[] { "NOT_AT_SHOP", "NOT_AT_BANK", "NOT_AT_CRAFTSMAN" })
            {
                var key = "economy.err." + code;
                var tr = Loc.BundledText("tr", key);
                // A language without the key gets the Turkish text back.
                Check(tr != key && Loc.BundledText("en", key) != tr, code + ": has a Turkish and an English text");
            }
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
