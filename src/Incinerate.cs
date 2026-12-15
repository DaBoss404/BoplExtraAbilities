using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Incinerate.
    /// - It has a long charge-up (it starts empty each round).
    /// - Use it like Time Stop (with its purple and orange glow): hold the button while you turn
    ///   around on the spot, faster and faster.
    /// - When it's ready, your hands clap together around a black hole, and every other bopple on
    ///   the map (except your teammates, and anyone who is a rock) crumbles away.
    /// - Bopples incinerated this way show up half crumbled on the end-of-round screen.
    ///
    /// The charging and the kill happen inside the game's synced simulation,
    /// so it's the same for everyone online.
    /// </summary>
    public static class Incinerate
    {
        /// <summary>Players incinerated this round.</summary>
        private static readonly HashSet<int> dusted = new HashSet<int>();

        public static bool WasDusted(int playerId) => dusted.Contains(playerId);

        internal static void NewRound()
        {
            // 'dusted' is kept until the next round actually starts: the end-of-round screen
            // needs it. It's cleared when the next round's players are set up.
        }

        internal static void ClearDusted() => dusted.Clear();

        /// <summary>The kill: everyone not on the caster's team dies (except rocks and Invincible bopples).</summary>
        internal static void Snap(int casterId, Vec2 where)
        {
            PlayerHandler handler = PlayerHandler.Get();
            Player caster = handler?.GetPlayer(casterId);
            if (caster == null) return;

            // Every bopple (and clone) that exists, in an order that's the same on every computer.
            var targets = new List<SlimeController>();
            foreach (SlimeController sc in Resources.FindObjectsOfTypeAll<SlimeController>())
            {
                if (sc == null || sc.IsDestroyed || !sc.gameObject.scene.IsValid()) continue;
                Player p = handler.GetPlayer(sc.playerNumber);
                if (p == null || !p.IsAlive || p.Team == caster.Team) continue;
                targets.Add(sc);
            }
            targets.Sort((a, b) =>
            {
                int c = a.playerNumber.CompareTo(b.playerNumber);
                if (c != 0) return c;
                c = a.body.position.x.CompareTo(b.body.position.x);
                return c != 0 ? c : a.body.position.y.CompareTo(b.body.position.y);
            });

            foreach (SlimeController sc in targets)
            {
                PlayerCollision col = sc.GetActivePlayerCollision();
                if (col == null || col.IsDestroyed) continue;
                // Someone who is a rock right now is too tough to be incinerated.
                if (col.GetComponent<BounceBall>() != null || col.GetComponentInParent<BounceBall>() != null) continue;
                SpriteRenderer look = col.GetComponent<SpriteRenderer>();
                Vector3 pos = col.transform.position;
                if (col.killPlayer(casterId, spawnEffect: false, ignoreInvulnerability: true, CauseOfDeath.Other))
                {
                    dusted.Add(sc.playerNumber);
                    DustEffect.Spawn(pos, look);
                }
            }
            SnapFlash.Show();
            AudioManager.Get()?.Play("smokeBombExplosion");
        }
    }

    /// <summary>What Incinerate casts: does the kill once, then removes itself.</summary>
    public class IncinerateSpell : MonoUpdatable, IPlayerIdHolder
    {
        private int casterId = -1;
        private bool done;

        public void Awake() => Updater.RegisterUpdatable(this);

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime)
        {
            if (done) return;
            done = true;
            Incinerate.Snap(casterId, GetComponent<FixTransform>().position);
            Updater.DestroyFix(gameObject);
        }

        public void SetPlayerId(int id) => casterId = id;
        public int GetPlayerId() => casterId;
        public Material GetPlayerMaterial() => PlayerHandler.Get()?.GetPlayer(casterId)?.Color;
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_IncineratePatch
    {
        [HarmonyPostfix]
        private static void Postfix() => Incinerate.NewRound();
    }

    [HarmonyPatch(typeof(GameSessionHandler), "SpawnPlayers")]
    internal static class GameSessionHandler_SpawnPlayers_IncineratePatch
    {
        [HarmonyPrefix]
        private static void Prefix() => Incinerate.ClearDusted();
    }

    // ------------------------------------------------------------------ visuals

    /// <summary>
    /// How Incinerate looks: while it charges, your bopple turns around on the spot, faster and
    /// faster: facing you, then side-on, then facing away, then the other side, then back to you.
    /// The clap at the end is the game's own Black Hole clap animation. Visual only.
    /// </summary>
    public class IncinerateVisual : MonoBehaviour
    {
        /// <summary>Turns per second at the start and at the end of the charge.</summary>
        private const float SlowTurns = 0.6f, FastTurns = 2.6f;

        private SpriteRenderer main, turner;
        private CastSpell spell;
        private float angle; // 0 = facing you, 180 = facing away

        private void Awake()
        {
            main = GetComponent<SpriteRenderer>();
            spell = GetComponent<CastSpell>();
            var go = new GameObject("Turner");
            go.transform.SetParent(transform, false);
            turner = go.AddComponent<SpriteRenderer>();
        }

        private void OnEnable() => angle = 0f;

        private void LateUpdate()
        {
            if (main == null || spell == null) return;

            // During the clap (and when it's done) the game's own animation shows as normal.
            if (spell.isCastingSpell || main.sprite == null)
            {
                angle = 0f;
                main.enabled = true;
                turner.enabled = false;
                return;
            }

            float castTime = Mathf.Max(0.1f, (float)spell.castTime);
            float charge = Mathf.Clamp01((float)spell.timeSinceActivation / castTime);
            angle = Mathf.Repeat(angle + Mathf.Lerp(SlowTurns, FastTurns, charge * charge) * 360f * Time.deltaTime, 360f);

            float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
            bool away = cos < 0f;
            main.enabled = false;
            turner.enabled = true;
            turner.sprite = away ? BackView.Of(main.sprite) : main.sprite;
            turner.sharedMaterial = main.sharedMaterial;
            turner.color = main.color;
            // Turning: it gets thin when side-on, and is mirrored on the second half of the turn.
            turner.flipX = main.flipX ^ (angle >= 180f);
            turner.flipY = main.flipY;
            turner.sortingLayerID = main.sortingLayerID;
            turner.sortingOrder = main.sortingOrder;
            turner.transform.localScale = new Vector3(Mathf.Max(0.06f, Mathf.Abs(cos)), 1f, 1f);
            turner.transform.localRotation = Quaternion.identity;
        }

        private void OnDisable()
        {
            if (main != null) main.enabled = true;
            if (turner != null) turner.enabled = false;
        }
    }

    /// <summary>
    /// The back of a bopple: a copy of its picture with the face (everything inside the outline)
    /// filled in with its body colour, so no eyes show when it faces away. Visual only.
    /// </summary>
    internal static class BackView
    {
        private static readonly Dictionary<Sprite, Sprite> cache = new Dictionary<Sprite, Sprite>();

        public static Sprite Of(Sprite front)
        {
            if (front == null) return null;
            if (cache.TryGetValue(front, out Sprite back)) return back ?? front;
            try { back = Make(front); }
            catch (System.Exception e)
            {
                AbilityRegistry.LogOnce("backView", "Could not make the bopple's back view: " + e.Message);
                back = null;
            }
            cache[front] = back;
            return back ?? front;
        }

        private static Sprite Make(Sprite source)
        {
            Rect r = source.textureRect;
            int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            if (w <= 2 || h <= 2) return null;

            // The game's pictures can't be read directly, so copy them through the graphics card.
            Texture src = source.texture;
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] px = copy.GetPixels32();

            // How far each pixel is from the outside (in pixels, up to a limit).
            int border = Mathf.Max(2, Mathf.RoundToInt(Mathf.Min(w, h) * 0.09f));
            var depth = new int[w * h];
            for (int i = 0; i < px.Length; i++) depth[i] = px[i].a > 200 ? border : 0;
            for (int pass = 0; pass < border; pass++)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (depth[i] == 0) continue;
                        int m = depth[i];
                        if (x == 0 || y == 0 || x == w - 1 || y == h - 1) m = 0;
                        else
                        {
                            m = Mathf.Min(m, depth[i - 1] + 1);
                            m = Mathf.Min(m, depth[i + 1] + 1);
                            m = Mathf.Min(m, depth[i - w] + 1);
                            m = Mathf.Min(m, depth[i + w] + 1);
                        }
                        depth[i] = m;
                    }

            // The body colour: the most common colour inside the outline.
            var counts = new Dictionary<int, int>();
            var sample = new Dictionary<int, Color32>();
            for (int i = 0; i < px.Length; i++)
            {
                if (depth[i] < border) continue;
                Color32 c = px[i];
                int key = (c.r >> 3) << 10 | (c.g >> 3) << 5 | (c.b >> 3);
                counts.TryGetValue(key, out int n);
                counts[key] = n + 1;
                if (n == 0) sample[key] = c;
            }
            if (counts.Count == 0) return null;
            int best = -1, bestN = -1;
            foreach (var kv in counts) if (kv.Value > bestN) { best = kv.Key; bestN = kv.Value; }
            Color32 body = sample[best];

            // Fill the inside with the body colour (keep the outline and the edge shading).
            for (int i = 0; i < px.Length; i++)
                if (depth[i] >= border) px[i] = new Color32(body.r, body.g, body.b, px[i].a);
            copy.SetPixels32(px);
            copy.Apply();
            copy.filterMode = src.filterMode;

            Vector2 pivot = new Vector2(source.pivot.x / source.rect.width, source.pivot.y / source.rect.height);
            return Sprite.Create(copy, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit);
        }
    }

    /// <summary>A bopple crumbling into ash and embers that blow away. Visual only.</summary>
    public class DustEffect : MonoBehaviour
    {
        private static Sprite speck;

        private struct Grain { public Transform t; public SpriteRenderer r; public Vector3 vel; public float delay; }

        private readonly List<Grain> grains = new List<Grain>();
        private SpriteRenderer ghost;
        private float age;

        public static void Spawn(Vector3 position, SpriteRenderer look)
        {
            var go = new GameObject("IncinerateAsh");
            go.transform.position = position;
            go.AddComponent<DustEffect>().Setup(look);
        }

        private void Setup(SpriteRenderer look)
        {
            if (speck == null)
            {
                var tex = new Texture2D(4, 4) { filterMode = FilterMode.Point };
                var px = new Color[16];
                for (int i = 0; i < 16; i++) px[i] = Color.white;
                tex.SetPixels(px);
                tex.Apply();
                speck = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 16f);
            }

            Color colour = new Color(0.55f, 0.45f, 0.35f);
            float size = 1.5f;
            int layer = 0, order = 10;
            if (look != null)
            {
                Material m = look.sharedMaterial;
                if (m != null && m.HasProperty("_ShadowColor")) colour = m.GetColor("_ShadowColor");
                if (look.sprite != null) size = Mathf.Max(0.5f, look.bounds.size.x);
                layer = look.sortingLayerID;
                order = look.sortingOrder;

                // A copy of the bopple that fades out from one side as it turns to dust.
                var g = new GameObject("Ghost");
                g.transform.SetParent(transform, false);
                g.transform.rotation = look.transform.rotation;
                g.transform.localScale = look.transform.lossyScale;
                ghost = g.AddComponent<SpriteRenderer>();
                ghost.sprite = look.sprite;
                ghost.sharedMaterial = look.sharedMaterial;
                ghost.flipX = look.flipX;
                ghost.sortingLayerID = layer;
                ghost.sortingOrder = order;
            }

            Color dust = Color.Lerp(colour, new Color(0.45f, 0.4f, 0.35f), 0.35f);
            var rng = new System.Random(GetInstanceID());
            for (int i = 0; i < 70; i++)
            {
                var go = new GameObject("Grain");
                go.transform.SetParent(transform, false);
                float px = ((float)rng.NextDouble() - 0.5f) * size;
                float py = ((float)rng.NextDouble() - 0.5f) * size;
                go.transform.localPosition = new Vector3(px, py, 0f);
                go.transform.localScale = Vector3.one * (0.6f + (float)rng.NextDouble() * 1.2f);
                var r = go.AddComponent<SpriteRenderer>();
                r.sprite = speck;
                // Mostly dark ash, some glowing embers.
                r.color = rng.NextDouble() < 0.3
                    ? Color.Lerp(new Color(1f, 0.45f, 0.08f), new Color(1f, 0.85f, 0.3f), (float)rng.NextDouble())
                    : Color.Lerp(dust, new Color(0.12f, 0.1f, 0.1f), 0.5f + (float)rng.NextDouble() * 0.4f);
                r.sortingLayerID = layer;
                r.sortingOrder = order + 1;
                grains.Add(new Grain
                {
                    t = go.transform,
                    r = r,
                    vel = new Vector3(2f + (float)rng.NextDouble() * 5f, 1f + (float)rng.NextDouble() * 3f, 0f),
                    // The side facing the wind goes first.
                    delay = (px / size + 0.5f) * 0.6f + (float)rng.NextDouble() * 0.3f,
                });
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (ghost != null)
            {
                Color c = ghost.color;
                c.a = Mathf.Clamp01(1f - age / 0.9f);
                ghost.color = c;
            }
            foreach (Grain g in grains)
            {
                float t = age - g.delay;
                if (t < 0f) continue;
                g.t.localPosition += g.vel * Time.deltaTime * Mathf.Min(1f, t * 3f);
                Color c = g.r.color;
                c.a = Mathf.Clamp01(1f - t / 1.6f);
                g.r.color = c;
            }
            if (age > 3f) Destroy(gameObject);
        }
    }

    /// <summary>A quick dark purple flash over the whole screen when Incinerate goes off. Visual only.</summary>
    public class SnapFlash : MonoBehaviour
    {
        private Image image;
        private float age;

        public static void Show()
        {
            var go = new GameObject("IncinerateFlash");
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var img = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            img.transform.SetParent(go.transform, false);
            var rt = img.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var flash = go.AddComponent<SnapFlash>();
            flash.image = img.GetComponent<Image>();
            flash.image.raycastTarget = false;
            flash.image.color = new Color(0.12f, 0.02f, 0.2f, 0.85f);
        }

        private void Update()
        {
            age += Time.unscaledDeltaTime;
            Color c = image.color;
            c.a = Mathf.Clamp01(0.85f - age * 1.4f);
            image.color = c;
            if (c.a <= 0f) Destroy(gameObject);
        }
    }

    // ------------------------------------------------------------------ end-of-round picture

    /// <summary>On the end-of-round screen, bopples that were incinerated are shown half crumbled away.</summary>
    [HarmonyPatch(typeof(AbilitySelectCircle), nameof(AbilitySelectCircle.SetPlayer))]
    internal static class AbilitySelectCircle_SetPlayer_DustPatch
    {
        private static readonly Dictionary<Sprite, Sprite> cache = new Dictionary<Sprite, Sprite>();

        [HarmonyPostfix]
        private static void Postfix(AbilitySelectCircle __instance, int id, bool isWinner)
        {
            if (isWinner || !Incinerate.WasDusted(id)) return;
            try
            {
                // Start from the ordinary, alive-looking bopple picture if there is one.
                HandleAbilitySelectUI ui = Object.FindObjectOfType<HandleAbilitySelectUI>();
                Sprite source = ui != null && ui.WinnerCharacters != null && ui.WinnerCharacters.Length > 0 && ui.WinnerCharacters[0] != null
                    ? ui.WinnerCharacters[0]
                    : __instance.loser?.characterImages?[2]?.sprite;
                if (source == null) return;
                if (!cache.TryGetValue(source, out Sprite dusty) || dusty == null)
                {
                    dusty = DustPicture.Make(source);
                    cache[source] = dusty;
                }
                if (dusty != null) __instance.SetCharacterSprite(dusty);
            }
            catch (System.Exception e)
            {
                AbilityRegistry.LogOnce("dustPicture", "Could not make the dust picture: " + e);
            }
        }
    }

    internal static class DustPicture
    {
        /// <summary>
        /// Copies a bopple picture and turns its right half to dust: a ragged edge, with grains
        /// drifting away up and to the right.
        /// </summary>
        public static Sprite Make(Sprite source)
        {
            Rect r = source.textureRect;
            int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            if (w <= 0 || h <= 0) return null;

            // The game's pictures can't be read directly, so copy them through the graphics card.
            Texture src = source.texture;
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] px = copy.GetPixels32();
            var outPx = new Color32[px.Length];
            var rng = new System.Random(12345);

            // Find the visible part so "half" means half of the bopple, not of the picture.
            int minX = w, maxX = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[y * w + x].a > 20) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); }
            if (maxX <= minX) return null;
            float mid = (minX + maxX) / 2f;
            float span = maxX - minX;

            for (int y = 0; y < h; y++)
            {
                // Ragged edge.
                float edge = mid + Mathf.Sin(y * 0.35f) * span * 0.04f + Mathf.Sin(y * 0.11f + 1.3f) * span * 0.06f;
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[y * w + x];
                    if (c.a == 0) continue;
                    float past = (x - edge) / (span * 0.5f); // 0 at the edge, 1 at the far side
                    if (past <= 0f)
                    {
                        outPx[y * w + x] = c;
                        continue;
                    }
                    // Past the edge: most pixels are gone; some become grains blown up and right.
                    if (rng.NextDouble() < 0.55 - past * 0.35)
                    {
                        int dx = (int)(past * span * 0.35f + rng.Next(0, 6));
                        int dy = (int)(past * span * 0.18f + rng.Next(-3, 5));
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h)
                        {
                            byte a = (byte)(c.a * Mathf.Clamp01(1.1f - past * 0.8f));
                            Color32 grain = new Color32((byte)(c.r * 0.85f), (byte)(c.g * 0.85f), (byte)(c.b * 0.85f), a);
                            outPx[ny * w + nx] = grain;
                        }
                    }
                }
            }
            copy.SetPixels32(outPx);
            copy.Apply();
            copy.filterMode = src.filterMode;

            Vector2 pivot = new Vector2(source.pivot.x / source.rect.width, source.pivot.y / source.rect.height);
            return Sprite.Create(copy, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit);
        }
    }
}
