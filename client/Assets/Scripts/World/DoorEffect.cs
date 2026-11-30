using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// A door swinging open and shut where someone goes through it (docs/protokol.md: others learn it
    /// only from PLAYER_LEAVE / PLAYER_ENTER next to a door). Two plain leaves over a dark doorway,
    /// until the buildings have door art of their own.
    /// </summary>
    public sealed class DoorEffect : MonoBehaviour
    {
        public const float Seconds = 0.7f;
        const float EntranceWidth = 2f, EntranceHeight = 1.5f; // inside: the gap in the front wall, tiles

        static Sprite pixel;
        Transform left, right;
        float width, height;
        float age;

        /// <summary>A white 1×1 tile sprite with its pivot bottom-left, to be scaled and coloured.</summary>
        public static Sprite Pixel
        {
            get
            {
                if (pixel != null) return pixel;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                return pixel = Sprite.Create(tex, new Rect(0, 0, 1, 1), Vector2.zero, 1f);
            }
        }

        /// <summary>
        /// Plays at a door. Outside, it covers the door painted on the building (<see cref="Venues"/>);
        /// inside, the entrance in the front wall below the inside point.
        /// </summary>
        public static DoorEffect Play(Transform parent, Areas.DoorSide side)
        {
            var look = Venues.Of(side.InteriorId);
            var bottom = side.Entering ? side.Point.y - look.DoorUp : side.Point.y + 1.5f;
            // Over the building (it stands north of the point), under whoever stands at the door.
            var order = side.Entering ? CharacterView.SortingOrderFor(side.Point.y) - 2 : MapView.OverlayOrder + 1;
            var go = new GameObject("Door " + side.DoorId);
            go.transform.SetParent(parent, false);
            go.transform.position = Coords.ToUnity(new Vector2(side.Point.x, bottom));
            var effect = go.AddComponent<DoorEffect>();
            var w = effect.width = side.Entering ? look.DoorWidth : EntranceWidth;
            effect.height = side.Entering ? look.DoorHeight : EntranceHeight;
            effect.Part("Way", new Color32(0x1d, 0x14, 0x1c, 0xff), order, -w / 2f, w);
            effect.left = effect.Part("Left", new Color32(0x7a, 0x48, 0x33, 0xff), order + 1, -w / 2f, w / 2f);
            effect.right = effect.Part("Right", new Color32(0x6a, 0x3d, 0x2c, 0xff), order + 1, w / 2f, -w / 2f);
            effect.Pose(0f);
            return effect;
        }

        Transform Part(string name, Color color, int order, float x, float partWidth)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0f, 0f);
            go.transform.localScale = new Vector3(partWidth, height, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Pixel;
            sr.color = color;
            sr.sortingOrder = order;
            return go.transform;
        }

        /// <summary>0 shut .. 1 wide open: each leaf narrows towards its hinge.</summary>
        public void Pose(float open)
        {
            var w = width / 2f * (1f - 0.85f * Mathf.Clamp01(open));
            left.localScale = new Vector3(w, height, 1f);
            right.localScale = new Vector3(-w, height, 1f);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Seconds)
            {
                Destroy(gameObject);
                return;
            }
            // Opens fast, stays a moment, shuts.
            var t = age / Seconds;
            Pose(t < 0.3f ? t / 0.3f : t > 0.65f ? (1f - t) / 0.35f : 1f);
        }
    }
}
