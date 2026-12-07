using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Draws the mod's pictures in code, so it needs no image files:
    /// the two ability icons, and the orange bomb used for the Black Hole Bomb.
    /// Flat colours and simple round shapes, to match the game's own icons
    /// (the game draws the ring around ability icons itself).
    /// </summary>
    internal static class IconPainter
    {
        public enum Kind { BlackHoleBomb, GravityGun, Slingshot, Rewind }

        private const int Size = 256;

        /// <summary>
        /// How much of the picture the round icon fills. The game's own icon pictures have empty
        /// space around the circle, so ours must too, or they show up much bigger than the rest.
        /// </summary>
        public const float IconFill = 0.68f;

        // Colours picked to sit with the game's palette.
        private static readonly Color Navy = new Color(0.09f, 0.27f, 0.47f);
        private static readonly Color DeepPurple = new Color(0.27f, 0.12f, 0.45f);
        private static readonly Color Purple = new Color(0.58f, 0.33f, 0.90f);
        private static readonly Color Lilac = new Color(0.86f, 0.72f, 1.00f);
        private static readonly Color Void = new Color(0.04f, 0.01f, 0.07f);
        private static readonly Color Yellow = new Color(1.00f, 0.84f, 0.20f);
        private static readonly Color YellowShade = new Color(0.92f, 0.62f, 0.10f);
        private static readonly Color Pink = new Color(1.00f, 0.38f, 0.78f);
        private static readonly Color Spark = new Color(1.00f, 0.75f, 0.25f);
        private static readonly Color Orange = new Color(1.00f, 0.52f, 0.10f);
        private static readonly Color OrangeLight = new Color(1.00f, 0.74f, 0.30f);
        private static readonly Color OrangeDark = new Color(0.80f, 0.30f, 0.05f);
        private static readonly Color Wood = new Color(0.62f, 0.38f, 0.18f);
        private static readonly Color WoodDark = new Color(0.42f, 0.24f, 0.10f);
        private static readonly Color Band = new Color(0.95f, 0.30f, 0.25f);
        private static readonly Color Leather = new Color(0.30f, 0.17f, 0.08f);
        private static readonly Color Cyan = new Color(0.35f, 0.92f, 1.00f);
        private static readonly Color CyanDark = new Color(0.10f, 0.55f, 0.75f);

        /// <param name="reference">A vanilla ability icon; ours copies its size and picture layout.</param>
        /// <remarks>
        /// The game's ability icons live on one big picture sheet, which also holds a white circle
        /// at a fixed spot. In matches the game tints that circle with your team colour and draws
        /// it behind each icon. So our icons get a sheet the same size, with the same white circle
        /// in the same spot, and the icon itself in the bottom-left corner.
        /// </remarks>
        public static Sprite PaintIcon(Kind kind, Sprite reference)
        {
            Shader2D draw = (u, v) =>
            {
                float x = u / IconFill, y = v / IconFill;
                switch (kind)
                {
                    case Kind.BlackHoleBomb: return BombIcon(x, y);
                    case Kind.Slingshot: return SlingshotIcon(x, y);
                    case Kind.Rewind: return RewindIcon(x, y);
                    default: return GunIcon(x, y);
                }
            };

            if (reference == null || reference.texture == null) return Paint(reference, draw, "Icon_" + kind);

            int sheetW = reference.texture.width, sheetH = reference.texture.height;
            int iconW = Mathf.Clamp(Mathf.RoundToInt(reference.rect.width), 16, sheetW);
            int iconH = Mathf.Clamp(Mathf.RoundToInt(reference.rect.height), 16, sheetH);

            var tex = new Texture2D(sheetW, sheetH, TextureFormat.RGBA32, false)
            {
                filterMode = reference.texture.filterMode,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoplExtraAbilities_Icon_" + kind,
            };
            var px = new Color32[sheetW * sheetH]; // starts fully transparent

            // The icon, bottom-left.
            for (int y = 0; y < iconH; y++)
                for (int x = 0; x < iconW; x++)
                    px[y * sheetW + x] = draw((x + 0.5f) / iconW * 2f - 1f, (y + 0.5f) / iconH * 2f - 1f);

            // The white team-colour circle, where the game looks for it.
            float cx = TeamCircle.z * sheetW, cy = TeamCircle.w * sheetH, r = TeamCircle.x * sheetW * 1.03f;
            int x0 = Mathf.Max(0, (int)(cx - r - 2)), x1 = Mathf.Min(sheetW - 1, (int)(cx + r + 2));
            int y0 = Mathf.Max(0, (int)(cy - r - 2)), y1 = Mathf.Min(sheetH - 1, (int)(cy + r + 2));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) - r;
                    float a = Mathf.Clamp01(0.5f - d);
                    if (a > 0f) px[y * sheetW + x] = new Color(1f, 1f, 1f, a);
                }

            tex.SetPixels32(px);
            tex.Apply();

            Vector2 pivot = new Vector2(reference.pivot.x / reference.rect.width, reference.pivot.y / reference.rect.height);
            return Sprite.Create(tex, new Rect(0, 0, iconW, iconH), pivot, reference.pixelsPerUnit);
        }

        /// <summary>Where the game expects the team circle on an icon sheet (radius, radius, centre x, centre y).</summary>
        public static readonly Vector4 TeamCircle = new Vector4(0.04882813f, 0.04882813f, 0.08300781f, 0.9287109f);

        /// <summary>
        /// The bomb that is held and thrown. Sized to the VISIBLE part of the vanilla grenade picture
        /// (its picture has empty space around it), so it matches the grenade's size and hitbox.
        /// </summary>
        public static Sprite PaintBomb(Sprite reference)
        {
            Sprite s = Paint(reference, (u, v) => Bomb(u * 1.1f, v * 1.1f), "BlackHoleBomb", useVisibleBounds: true);
            return s;
        }

        /// <summary>
        /// The slingshot you turn into: a wooden Y whose prongs point in the aim direction (to the
        /// right), with its band pulled back to a pouch on the left. Same size as the gun picture
        /// it replaces. The pouch is at <see cref="SlingshotPouch"/> (fraction of the half-width).
        /// </summary>
        public static Sprite PaintSlingshot(Sprite gunReference)
        {
            float world = 2f;
            if (gunReference != null)
            {
                Bounds b = gunReference.bounds;
                float m = Mathf.Max(b.size.x, b.size.y);
                if (m > 0.05f) world = m;
            }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoplExtraAbilities_Slingshot",
            };
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    px[y * Size + x] = SlingshotFrame((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size / world);
        }

        public const float SlingshotPouch = -0.55f;

        // ------------------------------------------------------------------ drawing helpers

        private delegate Color Shader2D(float u, float v);

        private static Sprite Paint(Sprite reference, Shader2D draw, string name, bool useVisibleBounds = false)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoplExtraAbilities_" + name,
            };

            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // -1..1 coordinates with the centre of the picture at 0,0
                    float u = (x + 0.5f) / Size * 2f - 1f;
                    float v = (y + 0.5f) / Size * 2f - 1f;
                    px[y * Size + x] = draw(u, v);
                }
            }
            tex.SetPixels(px);
            tex.Apply();

            float ppu = 100f;
            Vector2 pivot = new Vector2(0.5f, 0.5f);
            if (reference != null && reference.rect.width > 0f)
            {
                float rectWorld = reference.rect.width / reference.pixelsPerUnit;
                float worldSize = rectWorld;
                if (useVisibleBounds)
                {
                    // bounds = the drawn part only (when the game trimmed the picture's empty space).
                    Bounds vis = reference.bounds;
                    float visSize = Mathf.Max(vis.size.x, vis.size.y);
                    if (visSize > 0f && visSize < rectWorld * 0.95f)
                    {
                        worldSize = visSize;
                        pivot = new Vector2(0.5f - vis.center.x / visSize, 0.5f - vis.center.y / visSize);
                    }
                    else
                    {
                        worldSize = rectWorld * 0.55f; // no trim info: assume the usual empty border
                    }
                    Plugin.Log.LogInfo($"Grenade picture: {rectWorld:0.00} wide, visible part {visSize:0.00}; bomb drawn {worldSize:0.00} wide.");
                }
                else
                {
                    pivot = new Vector2(reference.pivot.x / reference.rect.width, reference.pivot.y / reference.rect.height);
                }
                ppu = Size / worldSize;
            }
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), pivot, ppu);
        }

        private static readonly Color Clear = new Color(0, 0, 0, 0);
        private const float Edge = 2.5f / Size; // anti-aliasing width

        /// <summary>1 inside a shape, 0 outside, smooth at the border. d = signed distance (negative inside).</summary>
        private static float Cover(float d) => Mathf.Clamp01(0.5f - d / Edge);

        /// <summary>Paint colour c over base b with coverage a.</summary>
        private static Color Over(Color b, Color c, float a)
        {
            if (a <= 0f) return b;
            float outA = a + b.a * (1f - a);
            if (outA <= 0f) return Clear;
            Color r = (c * a + b * b.a * (1f - a)) / outA;
            r.a = outA;
            return r;
        }

        private static float Circle(float x, float y, float cx, float cy, float r)
            => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        private static float RoundBox(float x, float y, float cx, float cy, float hw, float hh, float rad)
        {
            float dx = Mathf.Abs(x - cx) - hw + rad, dy = Mathf.Abs(y - cy) - hh + rad;
            float outside = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
            return outside + Mathf.Min(Mathf.Max(dx, dy), 0f) - rad;
        }

        // ------------------------------------------------------------------ pictures

        private static Color BombIcon(float x, float y) => Bomb(x, y);

        /// <summary>Round orange bomb with a black hole in it, a fuse and a spark.</summary>
        private static Color Bomb(float x, float y)
        {
            Color c = Clear;
            const float bx = -0.06f, by = -0.08f, br = 0.70f;

            // Fuse cap and fuse.
            c = Over(c, Navy, Cover(RoundBox(x, y, 0.38f, 0.52f, 0.14f, 0.10f, 0.04f)));
            float fuse = Mathf.Abs(Circle(x, y, 0.74f, 0.50f, 0.26f)) - 0.035f;
            if (x > 0.48f && y > 0.58f) c = Over(c, new Color(0.55f, 0.40f, 0.25f), Cover(fuse));
            // Spark at the end of the fuse.
            float sx = x - 0.82f, sy = y - 0.76f;
            float star = Mathf.Sqrt(sx * sx + sy * sy) - (0.10f + 0.05f * Mathf.Cos(Mathf.Atan2(sy, sx) * 5f));
            c = Over(c, Spark, Cover(star));
            c = Over(c, Color.white, Cover(Circle(x, y, 0.82f, 0.76f, 0.04f)));

            // Orange body.
            float body = Circle(x, y, bx, by, br);
            c = Over(c, Orange, Cover(body));
            if (body < 0f)
            {
                float px = x - bx, py = y - by;
                float r = Mathf.Sqrt(px * px + py * py) / br;
                float angle = Mathf.Atan2(py, px);

                // Darker orange swirl streaks being pulled into the hole.
                float spiral = Mathf.Sin(angle * 3f + Mathf.Log(r + 0.04f) * 6.5f);
                float arms = Mathf.SmoothStep(0.45f, 0.95f, spiral) * Mathf.SmoothStep(0.95f, 0.5f, r);
                c = Over(c, OrangeDark, arms * 0.8f);

                // Glowing rim around the black hole, then the black centre.
                c = Over(c, OrangeLight, Cover(Mathf.Abs(r - 0.50f) * br - 0.05f));
                c = Over(c, Void, Cover((r - 0.45f) * br));

                // Shine.
                c = Over(c, Color.white, Cover(RoundBox(x, y, bx - 0.34f, by + 0.38f, 0.10f, 0.05f, 0.05f)) * 0.6f);
            }
            return c;
        }

        /// <summary>Distance from point (x,y) to the line segment a-b.</summary>
        private static float Segment(float x, float y, float ax, float ay, float bx, float by)
        {
            float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            float ex = px - dx * t, ey = py - dy * t;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        /// <summary>The in-game slingshot: prongs to the right, band pulled back to the left.</summary>
        private static Color SlingshotFrame(float x, float y)
        {
            Color c = Clear;
            const float tipX = 0.62f, tipY = 0.55f, forkX = 0.10f, pouch = SlingshotPouch;

            // Back band (behind the wood).
            c = Over(c, Band, Cover(Segment(x, y, tipX, -tipY, pouch, -0.05f) - 0.035f));
            // Wood: short stem and two prongs, with a darker outline.
            float wood = Mathf.Min(Segment(x, y, -0.18f, 0f, forkX, 0f) - 0.09f,
                         Mathf.Min(Segment(x, y, forkX, 0f, tipX, tipY) - 0.075f,
                                   Segment(x, y, forkX, 0f, tipX, -tipY) - 0.075f));
            c = Over(c, WoodDark, Cover(wood - 0.03f));
            c = Over(c, Wood, Cover(wood));
            c = Over(c, OrangeLight, Cover(Segment(x, y, forkX + 0.05f, 0.08f, tipX - 0.04f, tipY - 0.02f) - 0.018f) * 0.6f);
            // Band ties on the tips.
            c = Over(c, Leather, Cover(Circle(x, y, tipX, tipY, 0.09f)));
            c = Over(c, Leather, Cover(Circle(x, y, tipX, -tipY, 0.09f)));
            // Front band, and the pouch.
            c = Over(c, Band, Cover(Segment(x, y, tipX, tipY, pouch, 0.05f) - 0.035f));
            c = Over(c, Leather, Cover(RoundBox(x, y, pouch - 0.05f, 0f, 0.09f, 0.24f, 0.08f)));
            return c;
        }

        /// <summary>Ability icon: a slingshot with a slime ball in the band, launching up-right.</summary>
        private static Color SlingshotIcon(float x, float y)
        {
            Color c = Clear;
            // Rotate so the slingshot points up-right.
            float a = 0.75f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            float rx = (x * ca + y * sa) * 0.95f, ry = (-x * sa + y * ca) * 0.95f;
            Color frame = SlingshotFrame(rx + 0.05f, ry);
            // Speed lines and a slime ball flying out.
            for (int i = -1; i <= 1; i++)
                c = Over(c, Navy, Cover(Segment(x, y, 0.15f + i * 0.12f, 0.45f - i * 0.12f, 0.45f + i * 0.12f, 0.75f - i * 0.12f) - 0.025f) * 0.7f);
            c = Over(c, frame, frame.a);
            c = Over(c, Yellow, Cover(Circle(x, y, -0.50f, -0.47f, 0.20f)));
            c = Over(c, Color.white, Cover(Circle(x, y, -0.44f, -0.40f, 0.05f)));
            c = Over(c, Navy, Cover(Circle(x, y, -0.54f, -0.42f, 0.035f)));
            return c;
        }

        /// <summary>Ability icon: a clock with a backwards arrow around it.</summary>
        private static Color RewindIcon(float x, float y)
        {
            Color c = Clear;
            float r = Mathf.Sqrt(x * x + y * y);
            float ang = Mathf.Atan2(y, x); // -pi..pi

            // Clock face.
            c = Over(c, Navy, Cover(r - 0.50f));
            c = Over(c, Color.white, Cover(r - 0.42f));
            for (int i = 0; i < 12; i += 3)
            {
                float t = i * Mathf.PI / 6f;
                c = Over(c, Navy, Cover(Segment(x, y, Mathf.Cos(t) * 0.30f, Mathf.Sin(t) * 0.30f, Mathf.Cos(t) * 0.37f, Mathf.Sin(t) * 0.37f) - 0.025f));
            }
            // Hands (pointing back in time).
            c = Over(c, Navy, Cover(Segment(x, y, 0f, 0f, 0f, 0.28f) - 0.035f));
            c = Over(c, Navy, Cover(Segment(x, y, 0f, 0f, -0.20f, -0.05f) - 0.035f));
            c = Over(c, Pink, Cover(r - 0.06f));

            // Arrow ring: an arc from the top, round the left side, to the bottom-right,
            // with the head pointing anticlockwise (= backwards).
            float ring = Mathf.Abs(r - 0.70f) - 0.075f;
            bool onArc = ang > 1.85f || ang < -0.30f; // leaves a gap at the top right
            if (onArc) c = Over(c, Cyan, Cover(ring));
            // Arrow head at the end of the arc (bottom right), pointing anticlockwise.
            float ha = -0.30f, hx = Mathf.Cos(ha) * 0.70f, hy = Mathf.Sin(ha) * 0.70f;
            float tx = -Mathf.Sin(ha), ty = Mathf.Cos(ha); // anticlockwise tangent
            float nx = Mathf.Cos(ha), ny = Mathf.Sin(ha); // outward
            float lx = (x - hx) * tx + (y - hy) * ty;            // along the arrow
            float lyy = (x - hx) * nx + (y - hy) * ny;           // across it
            float head = Mathf.Max(-lx - 0.02f, Mathf.Abs(lyy) * 1.1f + lx * 0.9f - 0.20f);
            c = Over(c, Cyan, Cover(head));
            return c;
        }

        /// <summary>Chunky yellow ray gun with a pink emitter, and a flip-arrow above it.</summary>
        private static Color GunIcon(float x, float y)
        {
            Color c = Clear;
            float gy = -0.12f;

            // Up/down flip arrow (pink up, faded down) above the gun.
            float ax = x - 0.10f;
            float upShaft = RoundBox(ax, y, 0f, 0.55f, 0.055f, 0.13f, 0.03f);
            float upHead = Mathf.Max(y - 0.86f, Mathf.Abs(ax) * 1.05f + (y - 0.86f) * 0.75f + 0.02f);
            upHead = Mathf.Max(upHead, 0.62f - y);
            c = Over(c, Pink, Cover(Mathf.Min(upShaft, upHead)));

            // Barrel with rings.
            c = Over(c, YellowShade, Cover(RoundBox(x, y, 0.25f, gy + 0.08f, 0.40f, 0.10f, 0.08f)));
            for (int i = 0; i < 3; i++)
                c = Over(c, Navy, Cover(RoundBox(x, y, 0.08f + i * 0.16f, gy + 0.08f, 0.025f, 0.11f, 0.02f)));

            // Emitter dish at the front.
            c = Over(c, Pink, Cover(RoundBox(x, y, 0.70f, gy + 0.08f, 0.08f, 0.22f, 0.07f)));
            c = Over(c, Color.white, Cover(RoundBox(x, y, 0.70f, gy + 0.18f, 0.025f, 0.06f, 0.02f)) * 0.8f);

            // Body and grip.
            c = Over(c, Yellow, Cover(RoundBox(x, y, -0.32f, gy + 0.05f, 0.30f, 0.22f, 0.16f)));
            float grip = RoundBox(x, y, -0.45f, gy - 0.32f, 0.12f, 0.24f, 0.08f);
            c = Over(c, YellowShade, Cover(grip));
            // Purple power window on the body.
            c = Over(c, Purple, Cover(Circle(x, y, -0.30f, gy + 0.07f, 0.11f)));
            c = Over(c, Lilac, Cover(Circle(x, y, -0.33f, gy + 0.11f, 0.04f)));

            return c;
        }
    }
}
