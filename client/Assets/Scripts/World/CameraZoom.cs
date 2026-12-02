using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// How far the camera stands back (docs/tasarim/15-gorsel-stil.md "Kamera"). A zoom is a whole
    /// number of screen pixels per art pixel, which keeps the pixel art sharp at every level.
    /// Pure, no scene needed.
    /// </summary>
    public static class CameraZoom
    {
        public const int PixelsPerTile = 32;
        /// <summary>The default zoom is the whole number nearest to screen height / this: about 24 tiles in view (Öneri).</summary>
        public const float DefaultHeightPerZoom = 24f * PixelsPerTile;
        /// <summary>
        /// The widest view, in tiles to each side of the centre. Must not pass the server's
        /// WORLD.viewRadius, or players would be missing at the edges of the screen.
        /// </summary>
        public const float MaxHalfWidth = 32f;
        /// <summary>How many zooms the mouse wheel steps through, from the farthest one in (Öneri).</summary>
        public const int Levels = 3;

        /// <summary>The smallest zoom (farthest view) a screen this wide may use.</summary>
        public static int Farthest(int screenWidth) =>
            Mathf.Max(1, Mathf.CeilToInt(screenWidth / (2f * PixelsPerTile * MaxHalfWidth)));

        public static int Default(int screenWidth, int screenHeight) =>
            Mathf.Max(Farthest(screenWidth), Mathf.RoundToInt(screenHeight / DefaultHeightPerZoom));

        /// <summary>
        /// The zoom for a screen and the player's choice, kept as steps from the default so that it
        /// means the same after the window changes size. Positive is closer.
        /// </summary>
        public static int For(int screenWidth, int screenHeight, int step)
        {
            var farthest = Farthest(screenWidth);
            var standard = Default(screenWidth, screenHeight);
            var closest = Mathf.Max(standard, farthest + Levels - 1);
            return Mathf.Clamp(standard + step, farthest, closest);
        }
    }
}
