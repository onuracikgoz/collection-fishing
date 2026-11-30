using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// How each venue looks and sounds, chosen by its id (docs/tasarim/21-harita-v1.md "Mekanlar").
    /// Only looks: nothing here changes the game. Everything is a placeholder until there is art
    /// and music: flat colours for floor and walls, a tint for the light, a few notes for the music.
    /// </summary>
    public static class Venues
    {
        public enum Floor { Planks, Marble, Boards }

        public sealed class Look
        {
            public Floor Floor;
            public Color32 FloorColor, FloorLine;
            public Color32 Wall, WallTrim, Beam;
            public Color32 CounterTop, CounterFront;
            /// <summary>The mat in the entrance: it has to stand out, it marks the way out.</summary>
            public Color32 Mat;
            /// <summary>The light: laid over the whole room, characters too.</summary>
            public Color Tint;
            /// <summary>Music placeholder: notes (semitones above A3) played in a loop, and seconds per note.</summary>
            public int[] Notes;
            public float NoteSeconds;
            /// <summary>The door painted on the building outside, in tiles: how far its bottom is above
            /// the door's outside point, its width and height. Measured from the building's picture.</summary>
            public float DoorUp = 1f, DoorWidth = 1.2f, DoorHeight = 2f;
        }

        static Color32 C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        static readonly Look Cafe = new Look
        {
            Floor = Floor.Planks, FloorColor = C(0xa8744c), FloorLine = C(0x7d5236),
            Wall = C(0xe8d3ab), WallTrim = C(0x7a4a38), Beam = C(0x45293f),
            CounterTop = C(0xc9935c), CounterFront = C(0x6e3f35), Mat = C(0x9e3d3d),
            Tint = new Color(1f, 0.72f, 0.3f, 0.12f), // warm yellow
            Notes = new[] { 3, 7, 10, 14, 10, 7, 5, 8 }, NoteSeconds = 0.55f,
            DoorUp = 1f, DoorWidth = 1.15f, DoorHeight = 2f,
        };

        static readonly Look Bank = new Look
        {
            Floor = Floor.Marble, FloorColor = C(0xd8ccb4), FloorLine = C(0xad9f88),
            Wall = C(0xc2b59c), WallTrim = C(0x3f5c4c), Beam = C(0x2e3d3a),
            CounterTop = C(0x8a6a45), CounterFront = C(0x4b382c), Mat = C(0x3f7a5c),
            Tint = new Color(0.75f, 0.85f, 1f, 0.08f), // cool and quiet
            Notes = new[] { 0, 7, 3, 10 }, NoteSeconds = 1.4f,
            DoorUp = 2.05f, DoorWidth = 2.2f, DoorHeight = 2.5f, // a double door above two steps
        };

        static readonly Look TackleShop = new Look
        {
            Floor = Floor.Boards, FloorColor = C(0x8c6a4e), FloorLine = C(0x5e4636),
            Wall = C(0x6f8f93), WallTrim = C(0x3c565e), Beam = C(0x2c3a44),
            CounterTop = C(0xb08a5e), CounterFront = C(0x59402f), Mat = C(0x2f6f8f),
            Tint = new Color(0.45f, 0.75f, 0.85f, 0.10f), // harbour light
            Notes = new[] { 5, 9, 12, 9, 5, 2 }, NoteSeconds = 0.7f,
            DoorUp = 1f, DoorWidth = 1.3f, DoorHeight = 2.4f,
        };

        /// <summary>A venue without its own entry yet: plain, so it still shows and works.</summary>
        static readonly Look Plain = new Look
        {
            Floor = Floor.Boards, FloorColor = C(0x8f7a63), FloorLine = C(0x655545),
            Wall = C(0xb4a48c), WallTrim = C(0x5a4a40), Beam = C(0x35282c),
            CounterTop = C(0xa8855f), CounterFront = C(0x54402f), Mat = C(0x7a4a5a),
            Tint = new Color(1f, 1f, 1f, 0f),
            Notes = new[] { 0, 4, 7, 4 }, NoteSeconds = 0.8f,
        };

        public static Look Of(string interiorId) => interiorId switch
        {
            "cafe" => Cafe,
            "bank" => Bank,
            "tackle_shop" => TackleShop,
            _ => Plain,
        };

        /// <summary>The venue's name in the player's language.</summary>
        public static string Name(string interiorId) => Loc.T("area." + interiorId);
    }
}
