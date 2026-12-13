using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BoplExtraAbilities
{
    /// <summary>
    /// The Gauntlet.
    /// - It has a long charge-up (it starts empty each round).
    /// - Use it: you turn into a golden gauntlet and float in place (built on the game's Time Stop
    ///   ability, so it works the same way: hold the button while it channels).
    /// - Then you snap, and every other bopple on the map (except your teammates) turns to dust.
    /// - Bopples dusted this way show up half turned to dust on the end-of-round screen.
    ///
    /// The charging and the snap happen inside the game's synced simulation,
    /// so it's the same for everyone online.
    /// </summary>
    public static class Gauntlet
    {
        /// <summary>Players turned to dust by a snap this round.</summary>
        private static readonly HashSet<int> dusted = new HashSet<int>();

        public static bool WasDusted(int playerId) => dusted.Contains(playerId);

        internal static void NewRound()
        {
            // 'dusted' is kept until the next round actually starts: the end-of-round screen
            // needs it. It's cleared when the next round's players are set up.
        }

        internal static void ClearDusted() => dusted.Clear();

        /// <summary>The snap: everyone not on the caster's team dies (except rocks and Invincible bopples).</summary>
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
                // Someone who is a rock right now is too tough to be snapped.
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

    /// <summary>What the Gauntlet casts: does the snap once, then removes itself.</summary>
    public class GauntletSnap : MonoUpdatable, IPlayerIdHolder
    {
        private int casterId = -1;
        private bool done;

        public void Awake() => Updater.RegisterUpdatable(this);

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime)
        {
            if (done) return;
            done = true;
            Gauntlet.Snap(casterId, GetComponent<FixTransform>().position);
            Updater.DestroyFix(gameObject);
        }

        public void SetPlayerId(int id) => casterId = id;
        public int GetPlayerId() => casterId;
        public Material GetPlayerMaterial() => PlayerHandler.Get()?.GetPlayer(casterId)?.Color;
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_GauntletPatch
    {
        [HarmonyPostfix]
        private static void Postfix() => Gauntlet.NewRound();
    }

    [HarmonyPatch(typeof(GameSessionHandler), "SpawnPlayers")]
    internal static class GameSessionHandler_SpawnPlayers_GauntletPatch
    {
        [HarmonyPrefix]
        private static void Prefix() => Gauntlet.ClearDusted();
    }

    // ------------------------------------------------------------------ visuals

    /// <summary>
    /// Draws the gauntlet instead of the Time Stop caster: your bopple squishes and stretches
    /// and morphs into a gauntlet in your own colour (with a golden cuff and the six stones),
    /// which punches up when it snaps. Visual only.
    /// </summary>
    public class GauntletVisual : MonoBehaviour
    {
        internal static Sprite OpenHand, OpenDetails, SnapHand, SnapDetails;

        private const float MorphSeconds = 0.4f;

        private SpriteRenderer main;
        private Transform root;
        private SpriteRenderer hand, details, blob;
        private CastSpell spell;
        private Ability ability;
        private float age, snapAge = -1f;
        private bool wasSnapping;

        private void Awake()
        {
            main = GetComponent<SpriteRenderer>();
            spell = GetComponent<CastSpell>();
            ability = GetComponent<Ability>();
            root = new GameObject("Gauntlet").transform;
            root.SetParent(transform, false);
            blob = Child("Blob");
            blob.transform.SetParent(transform, false); // not inside the growing gauntlet
            hand = Child("Hand");
            details = Child("Details");
        }

        private SpriteRenderer Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            return go.AddComponent<SpriteRenderer>();
        }

        private void OnEnable()
        {
            age = 0f;
            snapAge = -1f;
            wasSnapping = false;
        }

        private static float Elastic(float t)
        {
            // 0 -> overshoot -> 1, like a bouncy pop.
            t = Mathf.Clamp01(t);
            return 1f - Mathf.Cos(t * Mathf.PI * 2.5f) * Mathf.Exp(-t * 5f);
        }

        private void LateUpdate()
        {
            if (main == null) return;
            age += Time.deltaTime;
            main.enabled = false;

            // Your bopple and its colour.
            Material playerMat = null;
            Sprite slimeSprite = null;
            Color colour = Color.white;
            if (ability != null)
            {
                PlayerInfo info = ability.GetPlayerInfo();
                playerMat = info.playerMaterial;
                SpriteRenderer sr = info.slimeController != null ? info.slimeController.GetPlayerSprite() : null;
                if (sr != null) slimeSprite = sr.sprite;
                if (playerMat != null) colour = playerMat.GetColor(BoppleColors.MainColour);
            }
            colour.a = 1f;

            bool snapping = spell != null && spell.isCastingSpell;
            if (snapping && !wasSnapping) snapAge = 0f;
            wasSnapping = snapping;
            if (snapAge >= 0f) snapAge += Time.deltaTime;

            hand.sprite = snapping ? SnapHand : OpenHand;
            details.sprite = snapping ? SnapDetails : OpenDetails;
            hand.color = Color.Lerp(colour, Color.white, 0.12f);
            foreach (SpriteRenderer r in new[] { blob, hand, details })
            {
                r.sortingLayerID = main.sortingLayerID;
            }
            blob.sortingOrder = main.sortingOrder;
            hand.sortingOrder = main.sortingOrder + 1;
            details.sortingOrder = main.sortingOrder + 2;

            root.rotation = Quaternion.identity;
            blob.transform.rotation = Quaternion.identity;

            // The morph: the bopple stretches up and fades while the gauntlet pops out of it.
            float t = age / MorphSeconds;
            if (t < 1f && slimeSprite != null)
            {
                blob.enabled = true;
                blob.sprite = slimeSprite;
                if (playerMat != null) blob.sharedMaterial = playerMat;
                float squash = Mathf.Sin(Mathf.Clamp01(t * 1.4f) * Mathf.PI);
                blob.transform.localScale = new Vector3(1f - 0.45f * t, 1f + 0.6f * squash, 1f);
                blob.color = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0.3f, 1f, t));
            }
            else blob.enabled = false;

            float grow = Elastic((age - MorphSeconds * 0.25f) / MorphSeconds);
            Color fade = new Color(1f, 1f, 1f, Mathf.Clamp01((age - MorphSeconds * 0.2f) / (MorphSeconds * 0.4f)));
            hand.color = new Color(hand.color.r, hand.color.g, hand.color.b, fade.a);
            details.color = fade;

            // Gentle float while channelling; a punch when it snaps.
            float punch = snapAge >= 0f ? 1f + 0.3f * Mathf.Sin(Mathf.Clamp01(snapAge / 0.25f) * Mathf.PI) : 1f;
            float wobble = 1f + 0.03f * Mathf.Sin(age * 6f);
            root.localScale = new Vector3(grow * wobble * punch, grow * (2f - wobble) * punch, 1f);
            root.localPosition = new Vector3(0f, snapping ? 0f : Mathf.Sin(age * 3f) * 0.08f, 0f);
        }
    }

    /// <summary>A bopple crumbling into dust that blows away. Visual only.</summary>
    public class DustEffect : MonoBehaviour
    {
        private static Sprite speck;

        private struct Grain { public Transform t; public SpriteRenderer r; public Vector3 vel; public float delay; }

        private readonly List<Grain> grains = new List<Grain>();
        private SpriteRenderer ghost;
        private float age;

        public static void Spawn(Vector3 position, SpriteRenderer look)
        {
            var go = new GameObject("GauntletDust");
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
                r.color = Color.Lerp(dust, Color.black, (float)rng.NextDouble() * 0.3f);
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

    /// <summary>A quick white flash over the whole screen when the snap happens. Visual only.</summary>
    public class SnapFlash : MonoBehaviour
    {
        private Image image;
        private float age;

        public static void Show()
        {
            var go = new GameObject("GauntletSnapFlash");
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
            flash.image.color = new Color(1f, 0.95f, 0.8f, 0.85f);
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

    /// <summary>On the end-of-round screen, bopples that were snapped are shown half turned to dust.</summary>
    [HarmonyPatch(typeof(AbilitySelectCircle), nameof(AbilitySelectCircle.SetPlayer))]
    internal static class AbilitySelectCircle_SetPlayer_DustPatch
    {
        private static readonly Dictionary<Sprite, Sprite> cache = new Dictionary<Sprite, Sprite>();

        [HarmonyPostfix]
        private static void Postfix(AbilitySelectCircle __instance, int id, bool isWinner)
        {
            if (isWinner || !Gauntlet.WasDusted(id)) return;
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
