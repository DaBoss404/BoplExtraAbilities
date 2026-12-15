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
        public enum Kind { BlackHoleBomb, GravityGun, Incinerate, Invincible, Flame, SpeedUp, SlowDown }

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
                    case Kind.Incinerate: return IncinerateIcon(x, y);
                    case Kind.Invincible: return InvincibleIcon(x, y);
                    case Kind.Flame: return FlameShape(x * 0.85f, y * 0.85f + 0.08f, 0f, true);
                    case Kind.SpeedUp: return SpeedIcon(x, y, faster: true);
                    case Kind.SlowDown: return SpeedIcon(x, y, faster: false);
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

        /// <summary>A plain white filled circle, used behind our icons for the team colour.</summary>
        public static Sprite PaintDisc(float pixelsPerUnit)
            => PaintSquare((u, v) => new Color(1f, 1f, 1f, Cover(Mathf.Sqrt(u * u + v * v) - 0.985f)), "Disc", pixelsPerUnit);

        /// <summary>One frame of the fire left by the Flame ability.</summary>
        public static Sprite PaintFlame(int frame, float worldSize)
            => PaintSquare((u, v) => FlameShape(u, v, frame * 2.1f, false), "Flame" + frame, Size / Mathf.Max(0.2f, worldSize));

        /// <summary>A white five-pointed star with a soft grey edge (tinted in the game).</summary>
        public static Sprite PaintStar(float worldSize)
            => PaintSquare((u, v) =>
            {
                float d = StarDistance(u, v, 0.92f, 0.42f) + 0.06f;
                Color c = Over(Clear, new Color(0.55f, 0.55f, 0.6f), Cover(d - 0.06f));
                return Over(c, Color.white, Cover(d));
            }, "Star", Size / Mathf.Max(0.1f, worldSize));

        /// <summary>Signed distance to a sharp five-pointed star (outer and inner radius); negative inside.</summary>
        private static float StarDistance(float x, float y, float outer, float inner)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0; i < 10; i++)
            {
                float a0 = i * Mathf.PI / 5f, a1 = (i + 1) * Mathf.PI / 5f;
                float r0 = i % 2 == 0 ? outer : inner, r1 = i % 2 == 0 ? inner : outer;
                float x0 = Mathf.Sin(a0) * r0, y0 = Mathf.Cos(a0) * r0;
                float x1 = Mathf.Sin(a1) * r1, y1 = Mathf.Cos(a1) * r1;
                best = Mathf.Min(best, Segment(x, y, x0, y0, x1, y1));
                if ((y0 > y) != (y1 > y) && x < (x1 - x0) * (y - y0) / (y1 - y0) + x0) inside = !inside;
            }
            return inside ? -best : best;
        }

        /// <summary>A white ring (outline of a circle); thickness as a fraction of the radius.</summary>
        public static Sprite PaintRing(float pixelsPerUnit, float thickness)
            => PaintSquare((u, v) =>
            {
                float d = Mathf.Sqrt(u * u + v * v);
                return new Color(1f, 1f, 1f, Cover(Mathf.Abs(d - (0.985f - thickness / 2f)) - thickness / 2f));
            }, "Ring", pixelsPerUnit);

        private static Sprite PaintSquare(Shader2D draw, string name, float ppu)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoplExtraAbilities_" + name,
            };
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    px[y * Size + x] = draw((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), ppu);
        }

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

        /// <summary>A repeatable pseudo-random number 0..1 for a grid cell.</summary>
        private static float Hash(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967295f;
            }
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return (Mathf.Sqrt(dx * dx + dy * dy) - 1f) * Mathf.Min(rx, ry);
        }

        /// <summary>Smoothly joins two shapes (k = how round the join is).</summary>
        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
            return Mathf.Min(a, b) - h * h * k * 0.25f;
        }

        // A green bopple screaming: tall round head on a puddle of slime, eyes squeezed shut on
        // top, and a big open mouth.
        private static readonly Color BoppleGreen = new Color(0.38f, 0.93f, 0.47f);
        private static readonly Color BoppleGreenLight = new Color(0.62f, 1.00f, 0.68f);
        private static readonly Color BoppleGreenDark = new Color(0.24f, 0.74f, 0.34f);
        private static readonly Color BoppleLine = new Color(0.06f, 0.30f, 0.12f);

        private static float BoppleBody(float x, float y)
        {
            float head = Ellipse(x, y, 0f, 0.10f, 0.60f, 0.70f);
            float wavy = y + 0.035f * Mathf.Sin(x * 13f + 0.6f);
            float puddle = Ellipse(x, wavy, 0f, -0.60f, 0.84f, 0.15f);
            return SmoothMin(head, puddle, 0.30f);
        }

        private static float BoppleEye(float x, float y) => RoundBox(x, y, 0f, 0.66f, 0.26f, 0.13f, 0.12f);

        /// <summary>The bopple's whole outline, eyes included.</summary>
        private static float BoppleSolid(float x, float y) => Mathf.Min(BoppleBody(x, y), BoppleEye(x, y) + 0.04f);

        /// <summary>Turns (x, y) around (cx, cy) by angle a (radians).</summary>
        private static void Rotate(ref float x, ref float y, float cx, float cy, float a)
        {
            float dx = x - cx, dy = y - cy, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            x = cx + dx * ca + dy * sa;
            y = cy - dx * sa + dy * ca;
        }

        private static Color Bopple(float x, float y)
        {
            Color c = Clear;
            float body = BoppleBody(x, y);
            float inside = Cover(body);
            c = Over(c, BoppleLine, Cover(BoppleSolid(x, y) - 0.055f));
            c = Over(c, BoppleGreen, inside);
            c = Over(c, BoppleGreenDark, Cover(Ellipse(x, y, 0f, -0.66f, 0.95f, 0.15f)) * 0.7f * inside);  // shade on the puddle
            c = Over(c, BoppleGreenLight, Cover(Ellipse(x, y, -0.30f, 0.36f, 0.10f, 0.07f)) * 0.7f * inside); // shine

            // The line around the face.
            if (y < 0.45f) c = Over(c, BoppleLine, Cover(Mathf.Abs(Ellipse(x, y, 0.02f, 0.12f, 0.46f, 0.50f)) - 0.012f) * 0.55f);

            // Eyes squeezed shut: a white lump with a dark arc.
            float eye = BoppleEye(x, y);
            c = Over(c, BoppleLine, Cover(eye - 0.045f));
            c = Over(c, Color.white, Cover(eye));
            c = Over(c, BoppleLine, Cover(Mathf.Max(Mathf.Abs(Circle(x, y, 0f, 0.58f, 0.13f)) - 0.03f, 0.6f - y)));

            // The big screaming mouth, tilted a little, with a tongue.
            float mx = x, my = y;
            Rotate(ref mx, ref my, 0.03f, 0.02f, -0.22f);
            float mouth = Ellipse(mx, my, 0.03f, 0.02f, 0.34f, 0.21f);
            c = Over(c, BoppleLine, Cover(mouth - 0.04f));
            c = Over(c, new Color(0.45f, 0.22f, 0.22f), Cover(mouth));
            c = Over(c, new Color(0.86f, 0.42f, 0.45f), Cover(Mathf.Max(mouth, Ellipse(mx, my, 0.05f, -0.13f, 0.20f, 0.09f))));
            return c;
        }

        /// <summary>The Incinerate icon: a screaming bopple whose left half is crumbling into ash and embers.</summary>
        private static Color IncinerateIcon(float x, float y)
        {
            Color ash = new Color(0.30f, 0.27f, 0.27f);
            Color ember = new Color(1.00f, 0.55f, 0.12f);

            // The ragged line where the bopple is burning away.
            float Cut(float yy) => -0.12f + 0.07f * Mathf.Sin(yy * 9f + 0.5f) + 0.035f * Mathf.Sin(yy * 23f);

            Color c = Clear;

            // Ash grains blowing up and to the left from the missing half.
            const float g = 0.09f;
            int gx = Mathf.FloorToInt(x / g), gy = Mathf.FloorToInt(y / g);
            for (int ox = -1; ox <= 1; ox++)
                for (int oy = -1; oy <= 1; oy++)
                {
                    int cx = gx + ox, cy = gy + oy;
                    float px = (cx + 0.5f) * g + (Hash(cx, cy, 1) - 0.5f) * g * 0.6f;
                    float py = (cy + 0.5f) * g + (Hash(cx, cy, 2) - 0.5f) * g * 0.6f;
                    float past = Cut(py) - px;
                    if (past <= 0f) continue;
                    // Where the grain came from on the bopple before it drifted.
                    float drift = past * 0.4f;
                    if (BoppleSolid(px + drift, py - drift * 0.7f) > 0f) continue;
                    if (Hash(cx, cy, 3) > 0.85f - past * 0.75f) continue;
                    float r = g * (0.27f + 0.2f * Hash(cx, cy, 4)) * Mathf.Clamp01(1.2f - past);
                    bool isEmber = Hash(cx, cy, 5) < 0.3f;
                    c = Over(c, isEmber ? ember : ash, Cover(Circle(x, y, px, py, r)));
                }

            // The half that's still there, charred towards the edge.
            float cut = Cut(y);
            float keep = Cover(cut - x);
            Color b = Bopple(x, y);
            if (b.a > 0f && keep > 0f)
            {
                float burnt = Mathf.Clamp01(1f - (x - cut) / 0.2f);
                b = Over(b, ash, burnt * burnt * 0.8f * b.a * (BoppleBody(x, y) < 0f ? 1f : 0.3f));
                c = Over(c, new Color(b.r, b.g, b.b, 1f), b.a * keep);
            }
            // A glowing line right at the burning edge.
            if (BoppleSolid(x, y) < 0f) c = Over(c, ember, Cover(Mathf.Abs(x - cut) - 0.03f));
            return c;
        }

        private static readonly Color FireRed = new Color(0.95f, 0.22f, 0.10f);
        private static readonly Color FireOrange = new Color(1.00f, 0.55f, 0.08f);
        private static readonly Color FireYellow = new Color(1.00f, 0.88f, 0.30f);

        /// <summary>A flame: red outside, orange, then yellow in the middle. <paramref name="phase"/> makes it flicker.</summary>
        private static Color FlameShape(float x, float y, float phase, bool outlined)
        {
            Color c = Clear;
            // A teardrop: round at the bottom, pointed at the top, with a wobble.
            System.Func<float, float> layer = scale =>
            {
                float yy = (y + 0.35f) / scale;
                float wob = Mathf.Sin(yy * 5f + phase) * 0.08f * Mathf.Clamp01(yy);
                float xx = (x - wob) / scale;
                float bottom = Mathf.Sqrt(xx * xx + yy * yy) - 0.5f;
                float width = 0.5f * Mathf.Clamp01(1f - yy / 1.15f);
                float top = yy > 0f ? Mathf.Abs(xx) - width : 10f;
                return Mathf.Min(bottom, Mathf.Max(top, yy - 1.15f)) * scale;
            };
            if (outlined) c = Over(c, new Color(0.45f, 0.08f, 0.04f), Cover(layer(1f) - 0.05f));
            c = Over(c, FireRed, Cover(layer(1f)));
            c = Over(c, FireOrange, Cover(layer(0.7f) + 0.02f));
            c = Over(c, FireYellow, Cover(layer(0.42f) + 0.03f));
            return c;
        }

        /// <summary>Ability icon: a big golden star with little sparkles.</summary>
        private static Color InvincibleIcon(float x, float y)
        {
            Color c = Clear;
            float d = StarDistance(x, y + 0.04f, 0.86f, 0.40f);
            c = Over(c, YellowShade, Cover(d - 0.05f));
            c = Over(c, Yellow, Cover(d));
            c = Over(c, new Color(1f, 0.96f, 0.7f), Cover(StarDistance(x + 0.08f, y - 0.06f, 0.42f, 0.2f)) * 0.8f);
            // Sparkles.
            float[] sx = { -0.78f, 0.80f, 0.62f }, sy = { 0.62f, 0.55f, -0.72f };
            for (int i = 0; i < 3; i++)
            {
                float px = x - sx[i], py = y - sy[i];
                float spark = Mathf.Min(Mathf.Abs(px) * 4f + Mathf.Abs(py), Mathf.Abs(py) * 4f + Mathf.Abs(px)) - 0.16f;
                c = Over(c, Color.white, Cover(spark * 0.5f));
            }
            return c;
        }

        /// <summary>Ability icon: green "fast-forward" arrows, or orange arrows pointing the other way.</summary>
        private static Color SpeedIcon(float x, float y, bool faster)
        {
            Color c = Clear;
            if (!faster) x = -x; // mirror: the arrows point left
            {
                Color green = faster ? new Color(0.30f, 0.90f, 0.40f) : new Color(1.00f, 0.55f, 0.10f);
                Color dark = faster ? new Color(0.08f, 0.40f, 0.15f) : new Color(0.55f, 0.22f, 0.03f);
                // Speed lines.
                for (int i = -1; i <= 1; i++)
                    c = Over(c, Navy, Cover(Segment(x, y, -0.85f, i * 0.30f, -0.60f, i * 0.30f) - 0.04f) * 0.8f);
                for (int k = 0; k < 2; k++)
                {
                    float ox = -0.40f + k * 0.50f;
                    // A chevron: two thick strokes meeting at a point on the right.
                    float chev = Mathf.Min(Segment(x, y, ox, 0.48f, ox + 0.42f, 0f), Segment(x, y, ox + 0.42f, 0f, ox, -0.48f)) - 0.13f;
                    c = Over(c, dark, Cover(chev - 0.04f));
                    c = Over(c, green, Cover(chev));
                }
            }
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
