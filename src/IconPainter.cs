using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Draws the two ability icons in code, so the mod needs no image files.
    /// Flat colours and soft round shapes, to sit next to the game's own icons.
    /// </summary>
    internal static class IconPainter
    {
        public enum Kind { BlackHoleBomb, GravityGun }

        private const int Size = 256;

        /// <param name="reference">A vanilla ability icon; the new icon is made the same size on screen.</param>
        public static Sprite Paint(Kind kind, Sprite reference)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoplExtraAbilities_" + kind,
            };

            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // -1..1 coordinates, centre of the icon at 0,0
                    float u = (x + 0.5f) / Size * 2f - 1f;
                    float v = (y + 0.5f) / Size * 2f - 1f;
                    px[y * Size + x] = kind == Kind.BlackHoleBomb ? BlackHole(u, v) : Gun(u, v);
                }
            }
            tex.SetPixels(px);
            tex.Apply();

            float ppu = 100f;
            if (reference != null && reference.rect.width > 0f)
            {
                // Same world size as the vanilla icon.
                float worldWidth = reference.rect.width / reference.pixelsPerUnit;
                ppu = Size / worldWidth;
            }
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), ppu);
        }

        private static readonly Color Clear = new Color(0, 0, 0, 0);

        // Shared round background, so both icons look like a set.
        private static Color Background(float r, Color inner, Color outer)
        {
            if (r > 0.97f) return Clear;
            Color c = Color.Lerp(inner, outer, Mathf.SmoothStep(0f, 1f, r));
            if (r > 0.88f) c = Color.Lerp(c, Color.white, 0.85f); // white rim
            c.a = Mathf.Clamp01((0.97f - r) * 60f);              // smooth edge
            return c;
        }

        private static Color BlackHole(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            Color c = Background(r, new Color(0.30f, 0.16f, 0.48f), new Color(0.14f, 0.06f, 0.25f));
            if (c.a <= 0f || r > 0.88f) return c;

            // Swirl: spiral arms that wind tighter toward the middle.
            float angle = Mathf.Atan2(v, u);
            float spiral = Mathf.Sin(angle * 3f + Mathf.Log(r + 0.05f) * 7f);
            float arms = Mathf.SmoothStep(0.55f, 1f, spiral) * Mathf.SmoothStep(0.8f, 0.3f, r);
            c = Color.Lerp(c, new Color(0.85f, 0.62f, 1f), arms * 0.9f);

            // Bright ring around the dark core.
            float ring = Mathf.Exp(-Mathf.Pow((r - 0.32f) / 0.05f, 2f));
            c = Color.Lerp(c, new Color(1f, 0.9f, 1f), ring);

            // Dark centre.
            if (r < 0.28f) c = Color.Lerp(new Color(0.02f, 0.0f, 0.04f), c, Mathf.SmoothStep(0.22f, 0.28f, r));
            c.a = 1f;
            return c;
        }

        private static Color Gun(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            Color c = Background(r, new Color(0.22f, 0.45f, 0.75f), new Color(0.10f, 0.22f, 0.45f));
            if (c.a <= 0f || r > 0.88f) return c;

            Color light = new Color(0.95f, 0.92f, 1f);
            Color beam = new Color(0.80f, 0.55f, 1f);

            // Gun body: a rounded block on the left, barrel pointing right.
            bool body = Box(u, v, -0.55f, -0.05f, -0.15f, 0.22f);
            bool barrel = Box(u, v, -0.15f, 0.30f, 0.02f, 0.14f);
            bool grip = Box(u, v, -0.50f, -0.30f, -0.45f, -0.05f);
            if (body || barrel || grip) return Opaque(light);

            // Beam leaving the barrel.
            if (u > 0.30f && u < 0.78f && Mathf.Abs(v - 0.08f) < 0.035f) return Opaque(beam);

            // Up arrow ("gravity flips") at the top right.
            float ax = u - 0.50f, ay = v - 0.48f;
            bool shaft = Mathf.Abs(ax) < 0.05f && ay > -0.22f && ay < 0.10f;
            bool head = ay >= 0.05f && ay < 0.27f && Mathf.Abs(ax) < (0.27f - ay) * 0.9f;
            if (shaft || head) return Opaque(beam);

            // Down arrow (crossed out by the up arrow's colour) at the bottom right.
            float bx = u - 0.50f, by = v + 0.45f;
            bool dShaft = Mathf.Abs(bx) < 0.04f && by > -0.08f && by < 0.20f;
            bool dHead = by <= -0.04f && by > -0.22f && Mathf.Abs(bx) < (by + 0.22f) * 0.9f;
            if (dShaft || dHead) return Opaque(new Color(0.55f, 0.65f, 0.85f));

            return c;
        }

        private static bool Box(float u, float v, float x0, float x1, float y0, float y1)
            => u >= x0 && u <= x1 && v >= y0 && v <= y1;

        private static Color Opaque(Color c) { c.a = 1f; return c; }
    }
}
