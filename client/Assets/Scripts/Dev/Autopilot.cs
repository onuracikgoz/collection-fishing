using System;
using System.Collections;
using System.Linq;
using CollectionGame.Collection;
using CollectionGame.Economy;
using CollectionGame.Fishing;
using CollectionGame.Net;
using CollectionGame.World;
using UnityEngine;

namespace CollectionGame.Dev
{
    /// <summary>
    /// Test driver for builds, started from the command line (see client/README.md):
    ///   -cgUser NAME -cgServer Mercan [-cgBot fish|walk] [-cgSay TEXT] [-cgShot FILE.png] [-cgQuit SECONDS]
    ///   [-cgOpen bag,quests,market,board,settings,friends,book,profile,wardrobe] (windows open in the screenshot)
    /// Logs in, joins, walks to the pier, optionally fishes once, chats, takes a
    /// screenshot and quits, writing "[Autopilot]" lines to the player log. It only
    /// sends what a player could send; the server still decides everything.
    /// </summary>
    public class Autopilot : MonoBehaviour
    {
        /// <summary>
        /// A test argument: "-cgUser bob" on the command line, or "?cgUser=bob" in the
        /// page address of a web build.
        /// </summary>
        public static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];

            var url = Application.absoluteURL ?? "";
            var q = url.IndexOf('?');
            if (q < 0) return null;
            foreach (var pair in url.Substring(q + 1).Split('&'))
            {
                var eq = pair.IndexOf('=');
                if (eq > 0 && string.Equals("-" + pair.Substring(0, eq), name, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
            }
            return null;
        }

        public static bool Enabled => Arg("-cgUser") != null;

        // From the spawn, east of the fountain, to the end of the busy pier and a spot next to it (map v1).
        static readonly Vector2[] FisherPath = { new Vector2(88.5f, 60.5f), new Vector2(88.5f, 57f), new Vector2(107.5f, 57f) };
        static readonly Vector2[] WalkerPath = { new Vector2(88.5f, 60.5f), new Vector2(88.5f, 57.5f), new Vector2(104f, 57.5f) };

        WorldController world;

        static Autopilot instance;

        /// <summary>One autopilot for the whole run; it follows the player into each new world (server switch).</summary>
        public static void Attach(WorldController world)
        {
            if (instance == null)
            {
                instance = new GameObject(nameof(Autopilot)).AddComponent<Autopilot>();
                DontDestroyOnLoad(instance.gameObject);
            }
            instance.world = world;
        }

        void Log(string msg) => Debug.Log($"[Autopilot] {msg}");

        IEnumerator Start()
        {
            var mode = Arg("-cgBot") ?? "walk";
            var quitAfter = float.TryParse(Arg("-cgQuit") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var q) ? q : 0f;
            if (quitAfter > 0f) StartCoroutine(QuitLater(quitAfter));

            while (!world.Ready) yield return null;
            Log($"joined at {world.MyPosition}");

            var friend = Arg("-cgFriend");
            if (!string.IsNullOrEmpty(friend)) StartCoroutine(BefriendLoop(friend));
            if (mode == "social")
            {
                yield return Social(friend);
                yield break;
            }
            if (mode == "economy")
            {
                yield return EconomyTour();
                yield break;
            }
            if (mode == "sit")
            {
                yield return SitTour(Arg("-cgSeat") ?? "kafe_1");
                yield break;
            }

            if (Arg("-cgLayers") != null) StartCoroutine(DumpLayers());
            foreach (var p in mode == "fish" ? FisherPath : WalkerPath)
            {
                world.WalkTo(p);
                yield return new WaitForSeconds(0.2f);
                var until = Time.time + 15f;
                while (world.Walking && Time.time < until) yield return null;
            }
            Log($"arrived at {world.MyPosition}, corrections {world.Corrections}");

            var say = Arg("-cgSay");
            if (!string.IsNullOrEmpty(say)) world.Say(say);

            if (mode == "fish")
            {
                yield return Fish();
                // Show the catch off and wave to whoever is around.
                world.Social.SendEmote(Emotes.ShowFish);
                yield return new WaitForSeconds(2.5f);
                world.Social.SendEmote(Emotes.Wave);
                yield return new WaitForSeconds(1f);
                Log($"emotes seen {world.Social.EmotesSeen}");
                // With a friend coming over, keep greeting so they see it whenever they arrive.
                if (!string.IsNullOrEmpty(friend)) StartCoroutine(KeepWaving());
            }
            else yield return LookAtOthers();

            OpenWindows();
            yield return new WaitForSeconds(1.5f);
            var shot = Arg("-cgShot");
            if (!string.IsNullOrEmpty(shot))
            {
                ScreenCapture.CaptureScreenshot(shot);
                Log($"screenshot {shot}");
            }
            yield return new WaitForSeconds(0.5f);
            Log($"summary others {world.OthersInView}, bubbles {world.BubblesHeard}, corrections {world.Corrections}, energy {world.Fishing.Energy}/{world.Fishing.EnergyMax}");
        }

        /// <summary>-cgLayers [FILE.png]: logs our character's layer sprites every 0.3 s (walking and standing); with a file, two screenshots while walking.</summary>
        IEnumerator DumpLayers()
        {
            for (var i = 0; i < 60; i++)
            {
                var me = world.Me;
                if (me != null) Log($"layers moving={me.Moving} {me.LayerDump()}");
                var shot = Arg("-cgLayers");
                if ((i == 4 || i == 6) && shot.EndsWith(".png")) ScreenCapture.CaptureScreenshot(shot.Replace(".png", $"-{i}.png"));
                yield return new WaitForSeconds(0.3f);
            }
        }

        /// <summary>Walks the points one after another.</summary>
        IEnumerator Walk(System.Collections.Generic.IEnumerable<Vector2> route)
        {
            foreach (var p in route)
            {
                world.WalkTo(p);
                yield return new WaitForSeconds(0.2f);
                var until = Time.time + 25f;
                while (world.Walking && Time.time < until) yield return null;
            }
        }

        /// <summary>-cgBot sit [-cgSeat kafe_N]: walk to the café chair, SIT, report who sits where.</summary>
        IEnumerator SitTour(string seatId)
        {
            var seat = MapView.FindSeat(seatId);
            if (seat == null)
            {
                Log($"no seat {seatId}");
                yield break;
            }
            foreach (var p in new[] { new Vector2(80.5f, 74.5f), new Vector2(seat.Feet.x, 74.5f), seat.Feet + (seat.Row == 3 ? new Vector2(-0.9f, 0f) : seat.Row == 1 ? new Vector2(0.9f, 0f) : seat.Row == 0 ? new Vector2(0f, 0.9f) : new Vector2(0f, -0.9f)) })
            {
                world.WalkTo(p);
                yield return new WaitForSeconds(0.2f);
                var until = Time.time + 15f;
                while (world.Walking && Time.time < until) yield return null;
            }
            world.Sit(seatId);
            for (var i = 0; i < 20; i++)
            {
                yield return new WaitForSeconds(1.5f);
                Log($"seat {world.MySeat} at {world.MyPosition}; others seated: {world.OthersSeats}");
                var shot = Arg("-cgShot");
                if (i == 1 && !string.IsNullOrEmpty(shot))
                {
                    ScreenCapture.CaptureScreenshot(shot);
                    Log($"screenshot {shot}");
                }
            }
        }

        IEnumerator Fish()
        {
            var fishing = world.Fishing;
            // Play the reel by keeping the bar's middle under the fish.
            fishing.BotReel = reel => reel.Fish > reel.Bar + reel.Params.barSize / 2;

            // Keep fishing until a Tier item (a book record) comes up; junk does not count.
            for (var attempt = 1; attempt <= 8; attempt++)
            {
                fishing.Cast(world.MyPosition + new Vector2(3f, 0f));
                var until = Time.time + 40f;
                while (fishing.State != FishingController.Phase.Bite && fishing.State != FishingController.Phase.Idle && Time.time < until)
                    yield return null;
                if (fishing.State == FishingController.Phase.Bite)
                {
                    Log("bite, hooking");
                    fishing.Hook();
                }
                // A picture of the reel game halfway through, next to the final -cgShot.
                var shot = Arg("-cgShot");
                if (!string.IsNullOrEmpty(shot))
                {
                    while (fishing.State == FishingController.Phase.Hooked && Time.time < until) yield return null;
                    if (fishing.State == FishingController.Phase.Reeling)
                    {
                        yield return new WaitForSeconds(1f);
                        ScreenCapture.CaptureScreenshot(shot.Replace(".png", "-reel.png"));
                    }
                }
                while (fishing.State != FishingController.Phase.Idle && Time.time < until) yield return null;
                var end = fishing.LastEnd;
                Log($"attempt {attempt}: {fishing.LastOutcome} {end?.reason} {end?.defId}");
                if (fishing.LastOutcome == FishOutcome.Caught && end?.item != null && !string.IsNullOrEmpty(end.item.instanceId))
                {
                    if (end.book != null && !string.IsNullOrEmpty(end.book.page)) Log($"book {end.book.kind} on {end.book.page}, better {end.book.better}, complete {end.book.pageComplete}");
                    break;
                }
                yield return new WaitForSeconds(1f);
            }

            // Phase 3: a better copy is swapped in, then the book and the profile card.
            var collection = world.Collection;
            yield return new WaitForSeconds(0.5f);
            if (collection.SwapOffer != null)
            {
                Log("swapping the cleaner copy into the book");
                collection.AcceptSwap();
                yield return new WaitForSeconds(1f);
                Log($"book result {collection.LastResult?.ok} {collection.LastResult?.reason}");
            }
            collection.OpenBook(null, null);
            yield return WaitFor(() => collection.Book != null && collection.MyProfile != null, 5f);
            var book = collection.Book;
            if (book != null)
            {
                var filled = book.pages.SelectMany(p => p.records).Where(r => r.state == RecordState.Filled).Select(r => r.defId).ToArray();
                Log($"book score {book.score}, luck {book.luck}, pages {string.Join(" ", book.pages.Select(p => $"{p.id}:{p.found}/{p.total}"))}, filled {filled.Length}");
                var page = Array.FindIndex(book.pages, p => p.records.Any(r => r.state == RecordState.Filled));
                if (page >= 0) collection.PageIndex = page;
                if (filled.Length > 0)
                {
                    collection.SetShowcase(filled.Take(CollectionController.ShowcaseMax).ToArray());
                    yield return new WaitForSeconds(1f);
                }
            }
            collection.OpenProfile(null);
            yield return WaitFor(() => collection.Profile != null, 5f);
            var card = collection.Profile;
            if (card != null) Log($"profile {card.username}, score {card.score}, showcase {card.showcase?.Length ?? 0}");

            fishing.BagOpen = true;
            fishing.RefreshBag();
            yield return new WaitForSeconds(1f);
            var bag = fishing.Bag;
            if (bag != null)
                Log($"bag {bag.slotsUsed}/{bag.slotsMax}, items {bag.items?.Length ?? 0}, stacks {bag.stacks?.Length ?? 0}, energy {bag.energy}/{bag.energyMax}");
        }

        /// <summary>Walker: opens the first other player's profile card and book.</summary>
        IEnumerator LookAtOthers()
        {
            // -cgLookAfter SECONDS: give a fishing bot time to fill its book first.
            if (float.TryParse(Arg("-cgLookAfter") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wait))
                yield return new WaitForSeconds(wait);
            yield return WaitFor(() => world.OtherIds.Any(), 10f);
            var other = world.OtherIds.FirstOrDefault();
            if (other == null) yield break;
            var collection = world.Collection;
            collection.OpenProfile(other);
            yield return WaitFor(() => collection.Profile != null, 5f);
            var card = collection.Profile;
            if (card == null) yield break;
            Log($"other profile {card.username}, score {card.score}, showcase {card.showcase?.Length ?? 0}");
            collection.OpenBook(other, card.username);
            yield return WaitFor(() => collection.Book != null, 5f);
            if (collection.Book != null) Log($"other book score {collection.Book.score}");
        }

        /// <summary>
        /// Social bot: waits until the friend is mutual and online, goes to them ("Yanına git",
        /// across servers if needed, then once more on the same server), dances, and
        /// waits to see the friend's emotes.
        /// </summary>
        IEnumerator Social(string friendName)
        {
            FriendStatus target = null;
            var until = Time.time + 120f;
            while (target == null && Time.time < until)
            {
                world.Social.Refresh();
                yield return new WaitForSeconds(2f);
                target = world.Social.Status.Values.FirstOrDefault(f => f.username == friendName && f.online && !string.IsNullOrEmpty(f.matchId));
            }
            if (target == null)
            {
                Log($"friend {friendName} never showed up");
                yield break;
            }
            Log($"friend {target.username} on {target.serverName} at ({target.x:0.0}, {target.y:0.0}); me on {world.Net.MatchId == target.matchId}");

            var before = world;
            world.Social.GotoFriend(target);
            if (target.matchId != before.Net.MatchId)
            {
                yield return WaitFor(() => world != before && world.Ready, 15f);
                Log($"switched server, landed at {world.MyPosition}, {Vector2.Distance(world.MyPosition, new Vector2(target.x, target.y)):0.0} tiles from friend");
            }

            // Same-server "Yanına git" after the cooldown (the friend may have walked on).
            yield return new WaitForSeconds(3.5f);
            world.Social.Refresh();
            yield return new WaitForSeconds(1.5f);
            if (world.Social.Status.TryGetValue(target.userId, out var now))
            {
                world.Social.GotoFriend(now);
                yield return WaitFor(() => world.Social.LastTeleport != null, 5f);
                var t = world.Social.LastTeleport;
                Log(t == null ? "no TELEPORT" : $"teleport to ({t.x:0.0}, {t.y:0.0}) {t.reason}, friend at ({now.x:0.0}, {now.y:0.0})");
            }

            world.Social.SendEmote(Emotes.Dance);
            yield return WaitFor(() => world.Social.EmotesSeen >= 3, 240f);
            Log($"emotes seen {world.Social.EmotesSeen}");
            var shot = Arg("-cgShot");
            if (!string.IsNullOrEmpty(shot))
            {
                ScreenCapture.CaptureScreenshot(shot);
                Log($"screenshot {shot}");
            }
            yield return new WaitForSeconds(0.5f);
            Log($"summary others {world.OthersInView}, corrections {world.Corrections}");
        }

        /// <summary>
        /// Keeps asking (or accepting) until the friendship is mutual: the other bot's
        /// account may not exist yet when this one starts.
        /// </summary>
        IEnumerator BefriendLoop(string name)
        {
            var until = Time.time + 120f;
            while (Time.time < until)
            {
                var f = world.Social.Friends.FirstOrDefault(x => x.Username == name);
                if (f.Username == name && f.State == Connection.FriendMutual)
                {
                    Log($"friends with {name}");
                    yield break;
                }
                if (f.Username != name || f.State == Connection.FriendInviteReceived) world.Social.AddFriend(null, name);
                yield return new WaitForSeconds(1f);
                world.Social.Refresh();
                yield return new WaitForSeconds(4f);
            }
            Log($"no friendship with {name}");
        }

        IEnumerator KeepWaving()
        {
            while (true)
            {
                yield return new WaitForSeconds(4f);
                world.Social.SendEmote(Emotes.Wave);
                yield return new WaitForSeconds(4f);
                world.Social.SendEmote(Emotes.ShowFish);
            }
        }

        /// <summary>
        /// -cgBot economy: opens every Faz 4 tab and screenshots it (-cgShot base name,
        /// one file per tab), does one of each action, then walks to the bank for the stash.
        /// Give the account items first (dev_give, dev_stacks, dev_wallet) for full lists.
        /// </summary>
        IEnumerator EconomyTour()
        {
            var eco = world.Economy;
            var fishing = world.Fishing;
            var shot = Arg("-cgShot");
            eco.Show(EconomyController.Tab.Sell);
            yield return WaitFor(() => eco.Prices != null && fishing.Bag != null, 10f);
            Log($"catalog {(eco.Prices != null ? "ok" : "missing")}, bag {fishing.Bag?.slotsUsed}/{fishing.Bag?.slotsMax}, coin {eco.Coin}, dust {eco.Dust}");

            IEnumerator Shoot(string name)
            {
                yield return new WaitForSeconds(1.2f);
                if (string.IsNullOrEmpty(shot)) yield break;
                var file = shot.EndsWith(".png") ? shot.Substring(0, shot.Length - 4) + "-" + name + ".png" : shot + "-" + name + ".png";
                ScreenCapture.CaptureScreenshot(file);
                Log($"screenshot {file}");
                yield return new WaitForSeconds(0.3f);
            }

            IEnumerator Act(string what, long op, object body)
            {
                Log($"send {what}");
                world.Net.Send(op, body);
                yield return new WaitForSeconds(1.5f);
            }

            foreach (EconomyController.Tab tab in new[] { EconomyController.Tab.Sell, EconomyController.Tab.Merge, EconomyController.Tab.Craft, EconomyController.Tab.Shop })
            {
                eco.Show(tab);
                yield return Shoot(tab.ToString().ToLowerInvariant());
            }

            // One of each action; results land in the window's note and the log ([Economy] lines).
            eco.Show(EconomyController.Tab.Sell);
            var junk = fishing.Bag?.stacks?.FirstOrDefault(s => s.defId.Contains(".junk."));
            if (junk != null) yield return Act("SELL 1 " + junk.defId, OpCode.Sell, new ItemsAndStacksMsg { items = new string[0], stacks = new[] { new ItemStack { defId = junk.defId, count = 1 } } });
            yield return Shoot("sold");
            var group = fishing.Bag?.items?.GroupBy(i => i.defId).FirstOrDefault(g => g.Count() >= 3);
            if (group != null)
            {
                eco.Show(EconomyController.Tab.Merge);
                yield return Act("MERGE " + group.Key, OpCode.Merge, new MergeMsg { items = group.Take(3).Select(i => i.instanceId).ToArray() });
                yield return Shoot("merged");
            }
            eco.Show(EconomyController.Tab.Craft);
            yield return Act("CRAFT recipe.scale_charm", OpCode.Craft, new CraftMsg { recipeId = "recipe.scale_charm", items = new string[0] });
            yield return Shoot("crafted");
            eco.Show(EconomyController.Tab.Shop);
            yield return Act("BUY_BAIT bait.shiny 3", OpCode.BuyBait, new BuyBaitMsg { defId = "bait.shiny", count = 3 });
            yield return Act("REPAIR_ROD", OpCode.RepairRod, new EmptyMsg());
            yield return Shoot("shop-after");

            // Far from the bank the stash must refuse.
            eco.Show(EconomyController.Tab.Stash);
            yield return Act("STASH_OPEN far away", OpCode.StashOpen, new EmptyMsg());
            yield return Shoot("stash-far");
            eco.Open = false;

            var bank = eco.Prices?.Catalog.stash;
            // The bank is a venue: walk to its door, go in, walk to the counter.
            var target = bank != null && bank.range > 0 ? new Vector2(bank.x, bank.y) : new Vector2(210f, 47.5f);
            var bankId = Areas.At(target);
            if (!Areas.MainDoor(bankId, out var door)) door = target;
            // From the pier: back to the plaza, south down the middle road, then west along the village road.
            var route = new System.Collections.Generic.List<Vector2>();
            if (world.MyPosition.x > 88.5f)
            {
                route.Add(new Vector2(88.5f, world.MyPosition.y));
                route.Add(new Vector2(88.5f, 60.5f));
            }
            route.AddRange(new[] { new Vector2(80.5f, 60.5f), new Vector2(80.5f, 91.5f), new Vector2(door.x, 91.5f), door });
            yield return Walk(route);
            if (bankId != Areas.Outdoors)
            {
                Log($"door: {world.UseDoor()}");
                var wait = Time.time + 5f;
                while ((world.ThroughDoor || world.MyArea != bankId) && Time.time < wait) yield return null;
                Log($"inside '{world.MyArea}'");
                yield return Walk(new[] { target });
            }
            Log($"at bank? {world.MyPosition}, corrections {world.Corrections}");
            eco.Show(EconomyController.Tab.Stash);
            yield return Act("STASH_OPEN", OpCode.StashOpen, new EmptyMsg());
            var put = fishing.Bag?.items?.FirstOrDefault();
            if (put != null) yield return Act("STASH_PUT " + put.defId, OpCode.StashPut, new ItemsAndStacksMsg { items = new[] { put.instanceId }, stacks = new ItemStack[0] });
            yield return Shoot("stash");
            Log($"summary coin {eco.Coin}, dust {eco.Dust}, stash {eco.Stash?.slotsUsed}/{eco.Stash?.slotsMax}");
        }

        static IEnumerator WaitFor(Func<bool> done, float seconds)
        {
            var until = Time.time + seconds;
            while (!done() && Time.time < until) yield return null;
        }

        IEnumerator QuitLater(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            Log("quit");
            Application.Quit();
        }

        /// <summary>-cgOpen bag,quests,market,settings,friends: windows to have open in the screenshot.</summary>
        void OpenWindows()
        {
            var open = Arg("-cgOpen");
            if (string.IsNullOrEmpty(open)) return;
            foreach (var w in open.Split(','))
                switch (w.Trim())
                {
                    case "bag":
                        world.Fishing.BagOpen = true;
                        world.Fishing.RefreshBag();
                        break;
                    case "quests": world.Quests.Open = true; break;
                    case "market": world.Market.Show(Economy.MarketController.Tab.Stall); break;
                    case "board": world.Market.Show(Economy.MarketController.Tab.Board); break;
                    case "settings": world.Settings.Toggle(); break;
                    case "friends":
                        world.Social.FriendsOpen = true;
                        world.Social.Refresh();
                        break;
                    case "book": world.Collection.OpenBook(null, world.Net.Username); break;
                    case "profile": world.Collection.OpenProfile(null); break;
                    case "wardrobe": world.Wardrobe.Toggle(); break;
                }
            Log($"opened {open}");
        }
    }
}
