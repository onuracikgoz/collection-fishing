using System;
using System.Collections.Generic;
using System.Linq;
using CollectionGame.Collection;
using CollectionGame.Economy;
using CollectionGame.Fishing;
using CollectionGame.Net;
using CollectionGame.Social;
using CollectionGame.UI;
using CollectionGame.Wardrobe;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CollectionGame.World
{
    /// <summary>
    /// The map while connected to one server (world match): reads match messages,
    /// keeps our predicted character and everyone else in view, follows us with
    /// the camera and handles chat (Enter to type, Enter to send, Esc to cancel).
    /// Fishing lives in <see cref="FishingController"/>.
    /// </summary>
    public class WorldController : MonoBehaviour
    {
        const float BubbleSeconds = 6f;
        const int ChatMaxLength = 120; // server trims too (docs/protokol.md)

        Connection net;
        string serverName;
        Action<string> onDisconnected;

        Camera cam;
        CharacterView me;
        LocalMover mover;
        /// <summary>LOOK_SHOW for our own character (the wardrobe window waits for it after Kaydet).</summary>
        public event System.Action<LookShowMsg> LookShown;
        /// <summary>Our own character, null before WELCOME.</summary>
        public CharacterView Me => me;

        readonly Dictionary<string, (CharacterView view, RemoteMover mover)> others = new Dictionary<string, (CharacterView, RemoteMover)>();

        FishingController fishing;
        CollectionController collection;
        SocialController social;
        EconomyController economy;
        TradeController trade;
        MarketController market;
        QuestController quests;
        WardrobeController wardrobe;
        WhisperController whispers;
        SettingsController settings;
        WorldHud hud;
        FishingHud fishingHud;
        BagPanel bagPanel;
        NpcController npcs;
        bool inputLatched;
        MiniMap miniMap;
        readonly DoorFlow doors = new DoorFlow();
        WorldSounds sounds;
        /// <summary>No door effects for others until then: arriving somewhere brings a whole crowd into view.</summary>
        float quietUntil;
        const float QuietAfterArrival = 0.6f;
        /// <summary>Someone who appears or vanishes this near a door point went through it (Öneri).</summary>
        const float DoorEffectReach = 2f;
        /// <summary>Doors farther than this from us are off the screen: no effect, no sound.</summary>
        const float DoorEffectRange = 16f;

        /// <param name="switchServer">Joins another server beside a friend: (matchId, serverName, friendUserId).</param>
        public static WorldController Create(Connection net, string serverName, Action<string> onDisconnected, Action<string, string, string> switchServer)
        {
            var go = new GameObject("World");
            var world = go.AddComponent<WorldController>();
            world.net = net;
            world.serverName = serverName;
            world.onDisconnected = onDisconnected;
            world.social = new SocialController(net, switchServer);
            world.collection = new CollectionController(net) { AddFriend = world.social.AddFriend };
            world.fishing = new FishingController(net, go.transform, world.PositionOf, () => world.mover != null && world.mover.Synced);
            world.economy = new EconomyController(net, world.fishing, () => world.mover?.Position) { Crafted = world.collection.OnFishEnd };
            world.whispers = new WhisperController(net);
            world.trade = new TradeController(net, world.fishing, () => world.economy.Prices) { BookOutcome = world.collection.OnFishEnd };
            world.market = new MarketController(net, world.fishing, () => world.economy.Prices, () => world.mover?.Position)
            {
                OpenProfile = world.collection.OpenProfile,
                Whisper = world.whispers.OpenWith,
                AddFriend = world.social.AddFriend,
                BookOutcome = world.collection.OnFishEnd,
            };
            world.quests = new QuestController(net, world.fishing);
            world.wardrobe = new WardrobeController(net);
            world.LookShown += world.wardrobe.OnLookShown;
            world.npcs = new NpcController(go.transform);
            world.settings = new SettingsController(net)
            {
                BlockedCount = () => world.social.Friends.Count(f => f.State == Connection.FriendBlocked),
                OpenBlocked = () =>
                {
                    world.social.FriendsOpen = true;
                    world.social.Refresh();
                },
                Logout = () => onDisconnected?.Invoke(Loc.T("world.logged_out")),
            };
            world.collection.OfferTrade = world.trade.Offer;
            world.collection.Whisper = (id, name) => world.whispers.OpenWith(id, name);
            world.BuildHud();
            go.AddComponent<MapView>();
            world.sounds = new WorldSounds(go);
            return world;
        }

        // ---- used by the autopilot (Dev/Autopilot.cs) ----
        public bool Ready => mover != null;
        public Vector2 MyPosition => mover?.Position ?? Vector2.zero;
        public string MyFacing => mover?.Facing ?? Dir.Down;
        public bool Walking => mover != null && (mover.Target.HasValue || mover.Moving);
        public int OthersInView => others.Count;
        public IEnumerable<string> OtherIds => others.Keys;
        public FishingController Fishing => fishing;
        public CollectionController Collection => collection;
        public SocialController Social => social;
        public EconomyController Economy => economy;
        public TradeController Trade => trade;
        public MarketController Market => market;
        public QuestController Quests => quests;
        public WardrobeController Wardrobe => wardrobe;
        public WhisperController Whispers => whispers;
        public SettingsController Settings => settings;
        public Connection Net => net;

        /// <summary>The chat line, a uGUI field or any IMGUI text field has the keyboard: game keys are off.</summary>
        bool Typing => (hud != null && hud.ChatFocused) || UiRoot.Typing || GUIUtility.keyboardControl != 0;

        /// <summary>No walking or casting: typing, or a window is open (UiRoot.BlocksWorld).</summary>
        bool WorldBlocked => Typing || UiRoot.BlocksWorld;

        void BuildHud()
        {
            hud = new WorldHud
            {
                Submit = text =>
                {
                    if (!whispers.TryCommand(text)) net.Send(OpCode.Say, new SayMsg { text = text });
                },
            };
            bagPanel = new BagPanel(net, fishing, trade, () => economy.Prices, hud.Popup);
            CollectionGame.UI.Views.InspectView.PricesSource = () => economy.Prices;
            CollectionGame.UI.FloatLook.PricesSource = () => economy.Prices;
            fishingHud = new FishingHud();
            trade.Popup = hud.Popup;
            trade.DistanceTo = id =>
            {
                var them = PositionOf(id);
                return them.HasValue && mover != null ? Vector2.Distance(them.Value, mover.Position) : (float?)null;
            };
            market.Popup = hud.Popup;
            collection.Popup = hud.Popup;
            social.Popup = hud.Popup;
            economy.Popup = hud.Popup;
            // NPC windows open only next to their NPC (E or a click), see NpcController.
            npcs.Bind("quests", new NpcController.Window { IsOpen = () => quests.Open, Open = () => quests.Open = true, Close = () => quests.Open = false });
            npcs.Bind("merchant", new NpcController.Window { IsOpen = () => economy.MerchantOpen, Open = () => economy.Show(EconomyController.Tab.Sell), Close = economy.Hide });
            npcs.Bind("crafter", new NpcController.Window { IsOpen = () => economy.CrafterOpen, Open = () => economy.Show(EconomyController.Tab.Craft), Close = economy.Hide });
            npcs.Bind("banker", new NpcController.Window { IsOpen = () => economy.BankOpen, Open = () => economy.Show(EconomyController.Tab.Stash), Close = economy.Hide });
            social.Whisper = (id, name) => whispers.OpenWith(id, name);
            social.OpenProfile = collection.OpenProfile;
            social.OpenBook = collection.OpenBook;
            social.PmOff = () => settings.PmOff;
            social.SetPmOff = settings.SetPm;
            var v = hud.View;
            if (v == null) return;
            miniMap = new MiniMap(v.miniMap, net);
            WorldHud.On(v.emote, () => social.EmoteMenuOpen = !social.EmoteMenuOpen);
            WorldHud.On(v.market, () =>
            {
                if (market.Open) market.Open = false;
                else market.Show(MarketController.Tab.Stall);
            });
            WorldHud.On(v.friends, () =>
            {
                social.FriendsOpen = !social.FriendsOpen;
                if (social.FriendsOpen) social.Refresh();
            });
            WorldHud.On(v.profile, () =>
            {
                if (collection.ProfileOpen) collection.ProfileOpen = false;
                else collection.OpenProfile(null);
            });
            WorldHud.On(v.book, () =>
            {
                if (collection.BookOpen) collection.BookOpen = false;
                else collection.OpenBook(null, net.Username);
            });
            WorldHud.On(v.bag, () =>
            {
                fishing.BagOpen = !fishing.BagOpen;
                if (fishing.BagOpen) fishing.RefreshBag();
            });
            WorldHud.On(v.settings, settings.Toggle);
            if (v.wardrobe != null) WorldHud.On(v.wardrobe, wardrobe.Toggle);
            WorldHud.On(v.repair, () =>
            {
                if (mover == null || !npcs.TalkIfNear("merchant", mover.Position, () => economy.Show(EconomyController.Tab.Shop)))
                    Toasts.Show(Loc.T("world.repair_at_merchant"), true);
            });
            v.bait.Clicked = _ => fishing.CycleBait();
        }

        void OnDestroy()
        {
            hud?.Destroy();
            bubbles?.Destroy();
            miniMap?.Destroy();
            fishingHud?.Destroy();
            bagPanel?.Destroy();
            quests?.Destroy();
            wardrobe?.Destroy();
            npcs?.Destroy();
            collection?.Destroy();
            social?.Destroy();
            social?.DestroyEmotes();
            economy?.Destroy();
            settings?.Destroy();
            trade?.Destroy();
            market?.Destroy();
            whispers?.Destroy();
        }
        public void WalkTo(Vector2 target) => mover?.SetTarget(target);
        /// <summary>The venue we are in, "" outdoors.</summary>
        public string MyArea => mover == null ? Areas.Outdoors : Areas.At(mover.Position);
        public bool ThroughDoor => doors.Busy;

        /// <summary>E next to a door: ask the server to take us through. False when no door is in reach.</summary>
        public bool UseDoor()
        {
            if (mover == null || trade.Active || fishing.BlocksMovement) return false;
            if (!Areas.DoorInReach(mover.Position, out var side)) return false;
            doors.Request(side);
            return true;
        }
        public void Say(string text) => net.Send(OpCode.Say, new SayMsg { text = text });
        public int Corrections { get; private set; }
        public int BubblesHeard { get; private set; }

        Vector2? PositionOf(string id)
        {
            if (id == net.UserId) return mover?.Position;
            return others.TryGetValue(id, out var o) ? o.mover.Position : (Vector2?)null;
        }

        void Start()
        {
            cam = Camera.main;
            if (cam == null) cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            cam.orthographic = true;
            zoomStep = PlayerPrefs.GetInt(ZoomStepKey, 0);
            cam.backgroundColor = new Color(0.13f, 0.2f, 0.13f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            if (FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
        }

        void Update()
        {
            if (net.ClosedReason != null)
            {
                onDisconnected?.Invoke(net.ClosedReason);
                return;
            }

            while (net.TryDequeue(out var m)) Handle(m);
            while (net.TryDequeueNotice(out var n)) HandleNotice(n);

            var now = Time.time;
            if (mover != null)
            {
                // Keys or the mouse button still held from before a cast must not walk
                // (walking reels the line in): they count again once released.
                var blocked = WorldBlocked;
                var keys = Typing ? Vector2.zero : ReadKeys();
                var mouseHeld = Mouse.current != null && Mouse.current.leftButton.isPressed;
                // The trade window holds both players in place (the server ignores MOVE and CAST).
                // An open window does not stop walking (31.10.2026, Onur): a walk goes on, keys still
                // walk, clicks on the map still walk; only casting waits until the windows close.
                // Through a door too: a key held to walk in must be pressed again on the other side.
                if (fishing.BlocksMovement || trade.Active || doors.Frozen) inputLatched = true;
                else if (inputLatched && keys == Vector2.zero && !mouseHeld) inputLatched = false;
                var frozen = fishing.BlocksMovement || trade.Active || doors.Frozen || inputLatched;
                if (frozen) mover.ClearTarget();
                else ReadMouse();
                ReadZoomWheel();
                var move = mover.Tick(frozen ? Vector2.zero : keys, Time.deltaTime, now);
                if (move != null) net.Send(OpCode.Move, move);
                // SIT only after our last MOVE went out: a MOVE sent after it would stand us up again.
                if (pendingSeat != null && mover.Synced)
                {
                    net.Send(OpCode.Sit, new SitMsg { seatId = pendingSeat });
                    pendingSeat = null;
                }
                if (doors.TrySend(mover.Synced, now, out var doorOp, out var doorMsg)) net.Send(doorOp, doorMsg);
                var through = doors.Tick(Time.deltaTime, now);
                if (through != null) Arrive(through, now);
                sounds.Tick(Areas.At(mover.Position), Time.deltaTime);
                me.SetState(mover.Position, mover.Facing, mover.Moving);
                fishing.RightClickTaken = RightClickPlayer();
                fishing.Update(mover.Position, mover.Facing, Typing || trade.Active, blocked, cam);
                fishingHud.Tick(cam, me.transform.position, mover.Position, fishing);
                collection.Update(Typing);
                social.Update(Typing);
                if (!Typing && !doors.Frozen && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) UseWhatIsHere();
                economy.Update(Typing);
                market.Update(Typing);
                npcs.Update(mover.Position, Typing);
                bagPanel.Update();
                quests.Tick();
                wardrobe.Update(Typing);
                wardrobe.Tick();
                collection.Tick();
                social.Tick();
                social.TickEmotes();
                economy.Tick();
                Toasts.Tick();
                if (social.FriendsOpen && settings.PmNeedsLoad) settings.LoadPm();
                settings.Tick();
                trade.Tick();
                market.Tick();
                whispers.Tick();
                npcs.QuestsReady = quests.State != null && quests.State.complete && !quests.State.claimed;
                hud.Tick(serverName, others.Count + 1, fishing);
                miniMap?.Tick(mover.Position, npcs.Markers, others.Values.Select(o => o.mover.Position), npcs.QuestsReady);
                if (!Typing) hud.TryOpenChat();
            }

            foreach (var (view, remote) in others.Values)
            {
                remote.Update(now);
                view.SetState(remote.Position, remote.Facing, remote.Moving);
            }
        }

        void LateUpdate()
        {
            if (cam == null || me == null) return;
            PlaceCamera();
            // Chat bubbles stand above the name (and the status sign), uGUI under the windows.
            bubbles ??= new ChatBubbles();
            foreach (var v in AllCharacters()) v.BubbleAnchor = BubbleAnchorOf(v);
            bubbles.Tick(AllCharacters());
        }

        ChatBubbles bubbles;

        IEnumerable<CharacterView> AllCharacters()
        {
            if (me != null) yield return me;
            foreach (var (view, _) in others.Values) yield return view;
        }

        /// <summary>Screen point above a character's name (and status sign) where its bubble stack stands.</summary>
        Vector2 BubbleAnchorOf(CharacterView view)
        {
            var head = (Vector2)cam.WorldToScreenPoint(view.transform.position + new Vector3(0f, 1.75f, 0f));
            var line = ((Gui.Name != null ? Gui.Name.lineHeight : 14f) + 6f) * Gui.Scale;
            var up = line + 4f * Gui.Scale;
            if (social.StatusOf.TryGetValue(view.Id, out var status) && !string.IsNullOrEmpty(status)) up += line + 2f * Gui.Scale;
            return head + new Vector2(0f, up);
        }

        // E: get up when seated, else go through the door in reach, else sit. (NPCs answer E themselves.)
        void UseWhatIsHere()
        {
            if (me.Seat != null || !UseDoor()) ToggleSeat();
        }

        /// <summary>The screen is black: show the other side of the door, where the server put us.</summary>
        void Arrive(DoorResultMsg r, float now)
        {
            me.StandUp();
            npcs.CancelWalk();
            mover.Teleport(new Vector2(r.x, r.y), r.dir);
            me.SetState(mover.Position, mover.Facing, false);
            quietUntil = now + QuietAfterArrival;
        }

        void OnDoorResult(DoorResultMsg r)
        {
            var refused = doors.OnResult(r);
            if (refused != null)
            {
                Debug.Log($"[Door] {r.doorId} refused: {refused}");
                Toasts.Show(Loc.Reason("door", refused), true);
                return;
            }
            if (r.ok) sounds.Door();
        }

        /// <summary>Another player appeared or vanished: next to a door that means they went through it.</summary>
        void ShowDoorUse(Vector2 where, float now)
        {
            if (mover == null || doors.Busy || now < quietUntil) return;
            if (!Areas.DoorNear(where, DoorEffectReach, out var side)) return;
            var away = Vector2.Distance(side.Point, mover.Position);
            if (away > DoorEffectRange || Areas.At(side.Point) != Areas.At(mover.Position)) return;
            DoorEffect.Play(transform, side);
            sounds.Door(1f - away / DoorEffectRange);
        }

        // E: SIT on the nearest chair (the server decides and answers SEAT_SHOW), E again stands up.
        void ToggleSeat()
        {
            if (me.Seat != null)
            {
                Sit("");
                return;
            }
            var best = NearestSeat(mover.Position);
            if (best != null) Sit(best.Id);
        }

        string pendingSeat;

        // For the Autopilot (-cgBot sit).
        public void Sit(string seatId) => pendingSeat = seatId;
        public string MySeat => me != null && me.Seat != null ? me.Seat.Id : "";
        public string OthersSeats => string.Join(",", others.Values.Where(o => o.view.Seat != null).Select(o => o.view.DisplayName + "@" + o.view.Seat.Id));

        void OnSeatShow(SeatShowMsg s)
        {
            if (!string.IsNullOrEmpty(s.reason)) Debug.Log($"[Seat] SIT rejected: {s.reason}");
            var who = s.id == net.UserId ? me : others.TryGetValue(s.id ?? "", out var o) ? o.view : null;
            if (who == null) return;
            var seat = MapView.FindSeat(s.seatId);
            if (seat == null)
            {
                who.StandUp();
                return;
            }
            if (who == me)
            {
                mover.Teleport(seat.Feet); // the server put us on the seat; the next MOVE starts there
                me.SetState(mover.Position, mover.Facing, false);
            }
            who.SitOn(seat);
        }

        static MapView.MapSeat NearestSeat(Vector2 pos)
        {
            MapView.MapSeat best = null;
            var bestD = 1.5f; // SEATS.maxDistance (Öneri)
            foreach (var s in MapView.Seats)
            {
                var d = Vector2.Distance(s.Feet, pos);
                if (d <= bestD) { bestD = d; best = s; }
            }
            return best;
        }

        const string ZoomStepKey = "cg.zoomStep";
        const float ZoomStepEvery = 0.15f; // s; a trackpad swipe is a stream of wheel events (Öneri)
        int zoomStep;
        float zoomedAt;

        /// <summary>The mouse wheel over the map brings the camera one level closer or farther; the choice is kept.</summary>
        void ReadZoomWheel()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            var wheel = mouse.scroll.ReadValue().y;
            if (wheel == 0f || Time.unscaledTime - zoomedAt < ZoomStepEvery) return;
            // Over a window or a list the wheel scrolls that, and outside the game view it is not ours.
            var screen = mouse.position.ReadValue();
            if (UiRoot.PointerOverUi || Gui.IsOverUi(screen) || !new Rect(0f, 0f, Screen.width, Screen.height).Contains(screen)) return;
            var now = CameraZoom.For(Screen.width, Screen.height, zoomStep);
            var next = CameraZoom.For(Screen.width, Screen.height, now - CameraZoom.Default(Screen.width, Screen.height) + (wheel > 0f ? 1 : -1));
            if (next == now) return;
            zoomedAt = Time.unscaledTime;
            zoomStep = next - CameraZoom.Default(Screen.width, Screen.height);
            PlayerPrefs.SetInt(ZoomStepKey, zoomStep);
            PlayerPrefs.Save();
        }

        void PlaceCamera()
        {
            // Integer zoom keeps the pixel art sharp: one art pixel = zoom screen pixels.
            var zoom = CameraZoom.For(Screen.width, Screen.height, zoomStep);
            cam.orthographicSize = Screen.height / (2f * CameraZoom.PixelsPerTile * zoom);
            var halfH = cam.orthographicSize;
            var halfW = halfH * cam.aspect;
            var p = me.transform.position;
            var areaId = Areas.At(Coords.ToServer(p));
            var area = Areas.Rect(areaId);
            var x = Areas.ViewStart(p.x, 2 * halfW, area.x, area.width) + halfW;
            var y = -(Areas.ViewStart(-p.y, 2 * halfH, area.y, area.height) + halfH);
            cam.backgroundColor = areaId == Areas.Outdoors ? new Color(0.13f, 0.2f, 0.13f) : (Color)MapView.VoidColor;
            // One screen pixel in world units. The camera centre must sit on a pixel edge so tile edges land
            // on pixel edges: with an odd screen width or height (Free Aspect game view, a dragged window)
            // the centre is in the middle of a pixel, so shift it half a pixel, or the tiles sample their
            // neighbours on the sheet and thin lines flicker between them while walking (31.10.2026).
            var snap = 1f / (CameraZoom.PixelsPerTile * zoom);
            var halfX = Screen.width % 2 == 1 ? snap * 0.5f : 0f;
            var halfY = Screen.height % 2 == 1 ? snap * 0.5f : 0f;
            cam.transform.position = new Vector3(Mathf.Round(x / snap) * snap + halfX, Mathf.Round(y / snap) * snap + halfY, -10f);
        }

        void Handle(Connection.Incoming m)
        {
            var now = Time.time;
            switch (m.Op)
            {
                case OpCode.Welcome:
                {
                    var w = JsonUtility.FromJson<WelcomeMsg>(m.Json);
                    serverName = w.serverName;
                    var start = new Vector2(w.you.x, w.you.y);
                    quietUntil = now + QuietAfterArrival;
                    mover = new LocalMover(start);
                    fishing.OnWelcome(w);
                    economy.OnWelcome();
                    social.OnWelcome(w, net.UserId);
                    collection.LoadMine();
                    if (me == null)
                    {
                        me = CharacterView.Create(transform, w.you.id, net.Username, w.look);
                        me.IsLocal = true;
                    }
                    else me.SetLook(w.look);
                    me.SetState(start, mover.Facing, false);
                    break;
                }
                case OpCode.PlayerEnter:
                {
                    var e = JsonUtility.FromJson<PlayerEnterMsg>(m.Json);
                    if (e.id == net.UserId) break;
                    if (others.TryGetValue(e.id, out var known))
                    {
                        known.mover.Reset(e, now);
                        known.view.SetLook(e.look);
                        var knownSeat = MapView.FindSeat(e.seat);
                        if (knownSeat != null) known.view.SitOn(knownSeat);
                        else known.view.StandUp();
                        break;
                    }
                    ShowDoorUse(new Vector2(e.x, e.y), now);
                    var view = CharacterView.Create(transform, e.id, e.name, e.look);
                    var remote = new RemoteMover(e, now);
                    view.SetState(remote.Position, remote.Facing, remote.Moving);
                    var enterSeat = MapView.FindSeat(e.seat);
                    if (enterSeat != null) view.SitOn(enterSeat);
                    others[e.id] = (view, remote);
                    fishing.OnPlayerEnter(e);
                    social.OnPlayerEnter(e);
                    break;
                }
                case OpCode.PlayerLeave:
                {
                    var l = JsonUtility.FromJson<PlayerLeaveMsg>(m.Json);
                    if (others.TryGetValue(l.id, out var gone))
                    {
                        ShowDoorUse(gone.mover.Position, now);
                        Destroy(gone.view.gameObject);
                        others.Remove(l.id);
                    }
                    fishing.RemoveBobber(l.id);
                    break;
                }
                case OpCode.Snapshot:
                {
                    var s = JsonUtility.FromJson<SnapshotMsg>(m.Json);
                    if (s.players == null) break;
                    foreach (var p in s.players)
                        if (others.TryGetValue(p.id, out var o)) o.mover.Push(p, now);
                    break;
                }
                case OpCode.Correction:
                {
                    var c = JsonUtility.FromJson<CorrectionMsg>(m.Json);
                    if (mover != null && mover.ApplyCorrection(c))
                    {
                        Corrections++;
                        Debug.Log($"[World] CORRECTION seq {c.seq} → ({c.x:0.##}, {c.y:0.##})");
                    }
                    break;
                }
                case OpCode.Bobber:
                    fishing.OnBobber(JsonUtility.FromJson<BobberMsg>(m.Json), net.UserId);
                    break;
                case OpCode.ReelStart:
                    fishing.OnReelStart(JsonUtility.FromJson<ReelStartMsg>(m.Json));
                    break;
                case OpCode.FishEnd:
                {
                    var f = JsonUtility.FromJson<FishEndMsg>(m.Json);
                    others.TryGetValue(f.id ?? "", out var who);
                    fishing.OnFishEnd(f, net.UserId, who.view);
                    if (f.id == net.UserId)
                    {
                        collection.OnFishEnd(f);
                        market.OnFishEnd(f);
                    }
                    break;
                }
                case OpCode.BookResult:
                    collection.OnBookResult(JsonUtility.FromJson<BookResultMsg>(m.Json));
                    break;
                case OpCode.EconomyResult:
                    economy.OnEconomyResult(JsonUtility.FromJson<EconomyResultMsg>(m.Json));
                    break;
                case OpCode.CraftResult:
                    economy.OnCraftResult(JsonUtility.FromJson<CraftResultMsg>(m.Json));
                    break;
                case OpCode.ShopResult:
                    economy.OnShopResult(JsonUtility.FromJson<ShopResultMsg>(m.Json));
                    break;
                case OpCode.StashResult:
                    economy.OnStashResult(JsonUtility.FromJson<StashResultMsg>(m.Json));
                    break;
                case OpCode.Teleport:
                {
                    var t = JsonUtility.FromJson<TeleportMsg>(m.Json);
                    if (string.IsNullOrEmpty(t.reason) && mover != null)
                    {
                        doors.Cancel();
                        mover.Teleport(new Vector2(t.x, t.y));
                        me.SetState(mover.Position, mover.Facing, false);
                        quietUntil = now + QuietAfterArrival;
                        var behind = LakeMap.Doors.FirstOrDefault(d => d.id == t.doorId);
                        if (behind.id != null) Toasts.Show(Loc.T("door.friend_inside", ("place", Venues.Name(behind.interiorId))));
                    }
                    if (!market.OnTeleport(t) && (miniMap == null || !miniMap.OnTeleport(t))) social.OnTeleport(t);
                    break;
                }
                case OpCode.DoorResult:
                    OnDoorResult(JsonUtility.FromJson<DoorResultMsg>(m.Json));
                    break;
                case OpCode.SeatShow:
                    OnSeatShow(JsonUtility.FromJson<SeatShowMsg>(m.Json));
                    break;
                case OpCode.EmoteShow:
                {
                    var e = JsonUtility.FromJson<EmoteShowMsg>(m.Json);
                    var who = e.id == net.UserId ? me : others.TryGetValue(e.id ?? "", out var o) ? o.view : null;
                    social.OnEmote(e, who);
                    break;
                }
                case OpCode.ItemDiscardResult:
                    bagPanel.OnDiscardResult(JsonUtility.FromJson<ItemDiscardResultMsg>(m.Json));
                    break;
                case OpCode.ItemLockResult:
                    bagPanel.OnLockResult(JsonUtility.FromJson<ItemLockResultMsg>(m.Json));
                    break;
                case OpCode.LookShow:
                {
                    var l = JsonUtility.FromJson<LookShowMsg>(m.Json);
                    var who = l.id == net.UserId ? me : others.TryGetValue(l.id, out var o) ? o.view : null;
                    if (who != null) who.SetLook(l.look);
                    if (l.id == net.UserId) LookShown?.Invoke(l);
                    break;
                }
                case OpCode.EmoteStatusShow:
                    social.OnStatus(JsonUtility.FromJson<EmoteStatusShowMsg>(m.Json), net.UserId);
                    break;
                case OpCode.Announce:
                {
                    var a = JsonUtility.FromJson<AnnounceMsg>(m.Json);
                    var cond = economy.Prices != null ? Prices.ConditionName(a.condition) : a.condition;
                    Toasts.Announce(a.name, $"{a.tier} {FishingController.ItemName(a.defId)}", cond);
                    break;
                }
                case OpCode.TradeInvite:
                    trade.OnInvite(JsonUtility.FromJson<TradeInviteMsg>(m.Json));
                    break;
                case OpCode.TradeState:
                    trade.OnState(JsonUtility.FromJson<TradeStateMsg>(m.Json));
                    break;
                case OpCode.TradeEnd:
                    trade.OnEnd(JsonUtility.FromJson<TradeEndMsg>(m.Json));
                    break;
                case OpCode.StallState:
                    market.OnStallState(JsonUtility.FromJson<StallsMsg>(m.Json));
                    break;
                case OpCode.StallList:
                    market.OnStallList(JsonUtility.FromJson<StallListMsg>(m.Json));
                    break;
                case OpCode.StallResult:
                    market.OnStallResult(JsonUtility.FromJson<StallResultMsg>(m.Json));
                    break;
                case OpCode.BoardState:
                    market.OnBoardState(JsonUtility.FromJson<BoardStateMsg>(m.Json));
                    break;
                case OpCode.BoardResult:
                    market.OnBoardResult(JsonUtility.FromJson<BoardResultMsg>(m.Json));
                    break;
                case OpCode.QuestState:
                    quests.OnState(JsonUtility.FromJson<QuestStateMsg>(m.Json));
                    break;
                case OpCode.QuestClaimResult:
                    quests.OnClaimResult(JsonUtility.FromJson<QuestClaimResultMsg>(m.Json));
                    break;
                case OpCode.Bubble:
                {
                    var b = JsonUtility.FromJson<BubbleMsg>(m.Json);
                    BubblesHeard++;
                    if (b.id == net.UserId)
                    {
                        me?.Say(b.text, BubbleSeconds);
                        hud.AddLog(net.Username, b.text, "f9c22b");
                    }
                    else if (others.TryGetValue(b.id, out var o))
                    {
                        o.view.Say(b.text, BubbleSeconds);
                        hud.AddLog(o.view.DisplayName, b.text, "8fd3ff");
                    }
                    break;
                }
            }
        }

        /// <summary>Nakama's own friend notifications: a request came in, a request was accepted.</summary>
        const int FriendRequestCode = -2, FriendAcceptedCode = -3;

        [Serializable]
        class FriendNotice
        {
            public string username;
        }

        /// <summary>Live Nakama notifications (docs/protokol.md, bildirim kodları).</summary>
        void HandleNotice(Connection.Notice n)
        {
            switch (n.Code)
            {
                case NotifyCode.Whisper:
                    whispers.OnWhisper(JsonUtility.FromJson<WhisperNotice>(n.Json));
                    break;
                case NotifyCode.StallSold:
                    market.OnSold(JsonUtility.FromJson<StallSoldNotice>(n.Json));
                    break;
                case NotifyCode.Wardrobe:
                    wardrobe.OnChanged();
                    break;
                case NotifyCode.DeletionCancelled:
                    settings.OnDeletionCancelled();
                    break;
                case FriendRequestCode:
                {
                    var who = JsonUtility.FromJson<FriendNotice>(string.IsNullOrEmpty(n.Json) ? "{}" : n.Json)?.username ?? Loc.T("world.someone");
                    var id = n.SenderId;
                    Toasts.Notify(Loc.T("world.friend_request", ("name", who)), null, Toasts.Kind.Info, Loc.T("world.accept"), () => social.AddFriend(id, who));
                    if (social.FriendsOpen) social.Refresh();
                    break;
                }
                case FriendAcceptedCode:
                {
                    var who = JsonUtility.FromJson<FriendNotice>(string.IsNullOrEmpty(n.Json) ? "{}" : n.Json)?.username ?? Loc.T("world.someone");
                    Toasts.Show(Loc.T("world.friend_accepted", ("name", who)));
                    break;
                }
                case NotifyCode.LoginLinked:
                    Toasts.Show(Loc.T("world.login_linked"));
                    break;
                case NotifyCode.LoginUnlinked:
                    Toasts.Show(Loc.T("world.login_unlinked"));
                    break;
                default:
                    Debug.Log($"[World] notification {n.Code} {n.Subject} {n.Json}");
                    break;
            }
        }

        /// <summary>
        /// Right click on another player's character (31.10.2026, Onur): their menu (Profil, Fısılda,
        /// Engelle, Şikayet et...). True when it took the click, so the right click does not cast.
        /// </summary>
        bool RightClickPlayer()
        {
            var mouse = Mouse.current;
            if (mouse == null || cam == null || !mouse.rightButton.wasPressedThisFrame || UiRoot.PointerOverUi) return false;
            var screen = mouse.position.ReadValue();
            var world = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -cam.transform.position.z));
            CharacterView best = null;
            var bestD = float.MaxValue;
            foreach (var (view, _) in others.Values)
            {
                // The sprite stands on its feet: about a tile wide and two tall (with the name).
                var d = (Vector2)world - (Vector2)view.transform.position;
                if (Mathf.Abs(d.x) > 0.55f || d.y < -0.1f || d.y > 2.1f) continue;
                var dist = Mathf.Abs(d.x) + Mathf.Abs(d.y - 0.8f);
                if (dist < bestD)
                {
                    bestD = dist;
                    best = view;
                }
            }
            if (best == null) return false;
            PlayerMenu(best.Id, best.DisplayName);
            return true;
        }

        /// <summary>Click on another player's name (oyuncu-kart) or a right click on them: what can be done with them.</summary>
        void PlayerMenu(string id, string name)
        {
            var friend = social.Friends.Any(f => f.UserId == id && f.State == Connection.FriendMutual);
            hud.Popup.ShowMenu(name, Loc.T(friend ? "player.friend" : "player.player"), null, new (string, Action)[]
            {
                (Loc.T("player.profile"), () => collection.OpenProfile(id)),
                (Loc.T("player.whisper"), () => whispers.OpenWith(id, name)),
                (Loc.T("player.offer_trade"), () => trade.Offer(id, name)),
                (Loc.T("player.view_book"), () => collection.OpenBook(id, name)),
                (friend ? Loc.T("player.friend") : $"<color=#91db69>{Loc.T("player.add_friend")}</color>", friend ? (Action)null : () => social.AddFriend(id, name)),
                (Loc.T("player.block"), () => Block(id, name)),
                ($"<color=#e83b3b>{Loc.T("player.report")}</color>", () => collection.ReportMenu(id)),
            });
        }

        async void Block(string id, string name)
        {
            try
            {
                await net.BlockAsync(id);
                Toasts.Show(Loc.T("player.blocked", ("name", name)));
                social.Refresh();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[World] block failed: {e.Message}");
                Toasts.Show(Loc.T("player.block_failed"), true);
            }
        }

        static Vector2 ReadKeys()
        {
            var k = Keyboard.current;
            if (k == null) return Vector2.zero;
            var v = Vector2.zero;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y -= 1; // server y grows down
            if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y += 1;
            return v;
        }

        /// <summary>The left button went down on the map (not on a window, the HUD or a name tag).</summary>
        bool pressOnMap;

        void ReadMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null || cam == null) return;
            var screen = mouse.position.ReadValue();
            // Only a press that began on the map walks: a click or drag that starts inside a window
            // never reaches the map, even when the pointer leaves the window while held.
            if (mouse.leftButton.wasPressedThisFrame) pressOnMap = !UiRoot.PointerOverUi && !Gui.IsOverUi(screen);
            if (!mouse.leftButton.isPressed)
            {
                pressOnMap = false;
                return;
            }
            if (!pressOnMap || UiRoot.PointerOverUi || Gui.IsOverUi(screen)) return;
            GUIUtility.keyboardControl = 0; // clicking the world leaves a text field
            var world = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -cam.transform.position.z));
            var point = Coords.ToServer(world);
            // A click on an NPC walks there and talks on arrival.
            if (mouse.leftButton.wasPressedThisFrame && npcs.Click(point, mover.Position)) { }
            else if (mouse.leftButton.wasPressedThisFrame) npcs.CancelWalk();
            mover.SetTarget(point);
        }

        void OnGUI()
        {
            Gui.Begin();
            DrawLabels();
            DrawHud();
            DrawBlackout();
        }

        void DrawLabels()
        {
            if (cam == null) return;
            economy.DrawMarkers(cam);
            market.DrawMarkers(cam);
            if (me != null) DrawLabel(me, true);
            DrawDoorHint();
            if (npcs != null && mover != null)
                foreach (var view in npcs.Views) DrawNpcLabel(view);
            foreach (var (view, _) in others.Values)
                if (ClientSettings.ShowNames) DrawLabel(view, false);
        }

        /// <summary>"[E] Gir: Banka" over the door in reach.</summary>
        void DrawDoorHint()
        {
            if (mover == null || doors.Busy || me.Seat != null || !Areas.DoorInReach(mover.Position, out var side)) return;
            var label = "[E] " + (side.Entering ? Loc.T("door.enter", ("place", Venues.Name(side.InteriorId))) : Loc.T("door.exit"));
            var over = side.Entering ? side.Point + new Vector2(0f, -2.4f) : side.Point + new Vector2(0f, 1f);
            var at = Gui.ToGui(cam.WorldToScreenPoint(Coords.ToUnity(over)));
            var size = Gui.NameMe.CalcSize(new GUIContent(label)) + new Vector2(6f, 4f);
            var r = new Rect(at.x - size.x / 2f, at.y - size.y, size.x, size.y);
            if (UiRoot.Covers(Gui.ToScreen(r.center))) return;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), label, Gui.Shadow);
            GUI.Label(r, label, Gui.NameMe);
        }

        void DrawBlackout()
        {
            if (doors.Fade <= 0f) return;
            var matrix = GUI.matrix;
            var color = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = new Color(0f, 0f, 0f, doors.Fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = color;
            GUI.matrix = matrix;
        }

        void DrawNpcLabel(CharacterView view)
        {
            var label = npcs.Label(view, mover.Position);
            var at = Gui.ToGui(cam.WorldToScreenPoint(view.transform.position + new Vector3(0f, 1.75f, 0f)));
            var size = Gui.NameMe.CalcSize(new GUIContent(label)) + new Vector2(6f, 4f);
            var r = new Rect(at.x - size.x / 2f, at.y - size.y, size.x, size.y);
            if (UiRoot.Covers(Gui.ToScreen(r.center))) return;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), label, Gui.Shadow);
            GUI.Label(r, label, Gui.NameMe);
            Gui.Block(r);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) npcs.Click(view.ServerPos, mover.Position);
        }

        void DrawLabel(CharacterView view, bool isMe)
        {
            var feet = view.transform.position;
            var namePos = Gui.ToGui(cam.WorldToScreenPoint(feet + new Vector3(0f, 1.75f, 0f)));
            var nameStyle = isMe ? Gui.NameMe : Gui.Name;
            var nameSize = nameStyle.CalcSize(new GUIContent(view.DisplayName)) + new Vector2(6f, 4f);
            var nameRect = new Rect(namePos.x - nameSize.x / 2f, namePos.y - nameSize.y, nameSize.x, nameSize.y);
            // Behind a uGUI window: no name, emote or bubble drawn over it.
            if (UiRoot.Covers(Gui.ToScreen(nameRect.center))) return;
            GUI.Label(new Rect(nameRect.x + 1, nameRect.y + 1, nameRect.width, nameRect.height), view.DisplayName, Gui.Shadow);
            GUI.Label(nameRect, view.DisplayName, nameStyle);
            // Click a name to see that player's profile card.
            Gui.Block(nameRect);
            if (GUI.Button(nameRect, GUIContent.none, GUIStyle.none))
            {
                if (isMe) collection.OpenProfile(null);
                else PlayerMenu(view.Id, view.DisplayName);
            }

            // Status emote (emote-dunya): a small sign above the name until removed.
            if (social.StatusOf.TryGetValue(view.Id, out var status) && !string.IsNullOrEmpty(status))
            {
                var label = SocialController.StatusName(status);
                var size = Gui.Bubble.CalcSize(new GUIContent(label)) + new Vector2(6f, 0f);
                GUI.Box(new Rect(namePos.x - size.x / 2f, nameRect.y - size.y - 2f, size.x, size.y), label, Gui.Bubble);
                namePos.y -= size.y + 2f; // a chat bubble goes above it
            }

            if (view.EmoteText != null && Time.time < view.EmoteTextUntil)
            {
                // Emotes are written under the feet, so they never cover a chat bubble.
                var at = Gui.ToGui(cam.WorldToScreenPoint(feet));
                var text = $"*{view.EmoteText}*";
                var size = Gui.Emote.CalcSize(new GUIContent(text)) + new Vector2(6f, 2f);
                GUI.Label(new Rect(at.x - size.x / 2f + 1, at.y + 1, size.x, size.y), text, Gui.Shadow);
                GUI.Label(new Rect(at.x - size.x / 2f, at.y, size.x, size.y), text, Gui.Emote);
            }

        }

        void DrawHud()
        {
            if (mover == null) GUI.Label(new Rect(10, 80, 400, 24), Loc.T("login.busy.connecting"), Gui.HudBold);
            if (mover != null)
            {
                fishing.DrawGui(mover.Position);
                collection.DrawGui();
                social.DrawGui();
                economy.DrawGui();
            }

        }
    }
}
