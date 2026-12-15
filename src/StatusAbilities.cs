using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Invincible, a press-and-go ability (built like the game's Teleport): for 4 seconds nothing
    /// can kill you except falling in the water (or off the map), and anyone you run into dies.
    /// Stars in your colour spin around you. (Flame is in FlameBurst.cs.)
    /// And the effects of the Speed Up and Slow Down guns (see GravityGun.cs): whoever is hit
    /// gets faster for 6 seconds or slower for 5 seconds.
    ///
    /// Everything that affects the game runs inside its synced simulation with its own
    /// fixed-point numbers, so it's the same for everyone online.
    /// </summary>
    public static class PlayerEffects
    {
        public enum Kind { Invincible, Flame, SpeedUp, SlowDown }

        public static readonly Fix InvincibleSeconds = (Fix)4L;
        public static readonly Fix SpeedUpSeconds = (Fix)6L;
        public static readonly Fix SlowDownSeconds = (Fix)5L;

        /// <summary>How much faster/slower (1 = normal).</summary>
        public static readonly Fix SpeedUpFactor = (Fix)1.6f;
        public static readonly Fix SlowDownFactor = (Fix)0.5f;

        private static Fix Now => Updater.SimTimeSinceLevelLoaded;

        // playerId -> end time, per effect
        private static readonly Dictionary<int, Fix> invincible = new Dictionary<int, Fix>();
        private static readonly Dictionary<int, Fix> speedUntil = new Dictionary<int, Fix>();
        private static readonly Dictionary<int, Fix> speedFactor = new Dictionary<int, Fix>();

        private static bool Active(Dictionary<int, Fix> d, int id) => d.TryGetValue(id, out Fix until) && Now < until;

        public static bool IsInvincible(int id) => Active(invincible, id);

        public static Fix TimeFactor(int id)
            => Active(speedUntil, id) && speedFactor.TryGetValue(id, out Fix f) ? f : Fix.One;

        /// <summary>Starts an effect (called when the ability is used, inside the synced simulation).</summary>
        public static void Begin(Kind kind, int casterId)
        {
            PlayerHandler handler = PlayerHandler.Get();
            Player caster = handler?.GetPlayer(casterId);
            if (caster == null) return;

            switch (kind)
            {
                case Kind.Invincible:
                    invincible[casterId] = Now + InvincibleSeconds;
                    StarsVisual.Show(casterId, InvincibleSeconds);
                    AudioManager.Get()?.Play("transform1");
                    break;
            }
        }

        /// <summary>Speed Up / Slow Down gun hit: that player gets faster or slower for a while.</summary>
        public static void ChangeSpeed(int playerId, bool faster)
        {
            // Hit with the opposite gun while sped up / slowed down: back to normal speed.
            if (Active(speedUntil, playerId) && speedFactor.TryGetValue(playerId, out Fix current)
                && (current > Fix.One) != faster)
            {
                speedUntil.Remove(playerId);
                speedFactor.Remove(playerId);
                StatusVisual.Hide(playerId);
                AudioManager.Get()?.Play("return");
                return;
            }
            Fix seconds = faster ? SpeedUpSeconds : SlowDownSeconds;
            speedUntil[playerId] = Now + seconds;
            speedFactor[playerId] = faster ? SpeedUpFactor : SlowDownFactor;
            StatusVisual.Show(playerId, faster ? Kind.SpeedUp : Kind.SlowDown, seconds);
            AudioManager.Get()?.Play(faster ? "dash" : "shrink");
        }

        /// <summary>Runs every tick for each player, after the game has updated them.</summary>
        internal static void Tick(Player p)
        {
            if (p == null) return;

            FlameBurst.Tick(p);
            if (!p.IsAlive) return;
            List<PlayerCollision> mine = SlimeRegistry.ActiveCollisions(p.Id);

            // Invincible: anyone you run into dies.
            if (IsInvincible(p.Id) && mine.Count > 0)
            {
                foreach (Player other in PlayerHandler.Get().PlayerList())
                {
                    // Two Invincible bopples bump: they bounce apart and leave a white hole.
                    if (other != null && other.Id > p.Id && other.IsAlive && IsInvincible(other.Id)) TryClash(p, other, mine);

                    if (other == null || other.Id == p.Id || other.Team == p.Team || !other.IsAlive) continue;
                    foreach (PlayerCollision theirs in SlimeRegistry.ActiveCollisions(other.Id))
                    {
                        foreach (PlayerCollision me in mine)
                        {
                            Fix reach = Radius(me) + Radius(theirs);
                            if (Vec2.SqrMagnitude(theirs.body.position - me.body.position) < reach * reach)
                            {
                                theirs.killPlayer(p.Id, spawnEffect: true, ignoreInvulnerability: false, CauseOfDeath.Other);
                                break;
                            }
                        }
                    }
                }
            }
        }

        /// <summary>How hard two Invincible bopples bounce off each other.</summary>
        public static readonly Fix ClashPushSpeed = (Fix)18L;
        /// <summary>How long the white hole from a clash lasts.</summary>
        public static readonly Fix ClashWhiteHoleSeconds = (Fix)2.5f;
        private static readonly Fix ClashCooldown = (Fix)1.5f;
        private static readonly Dictionary<long, Fix> lastClash = new Dictionary<long, Fix>();

        private static void TryClash(Player a, Player b, List<PlayerCollision> mine)
        {
            long pair = (long)a.Id * 1000 + b.Id;
            if (lastClash.TryGetValue(pair, out Fix last) && Now < last + ClashCooldown) return;
            foreach (PlayerCollision theirs in SlimeRegistry.ActiveCollisions(b.Id))
            {
                foreach (PlayerCollision me in mine)
                {
                    Vec2 between = theirs.body.position - me.body.position;
                    Fix reach = Radius(me) + Radius(theirs);
                    if (Vec2.SqrMagnitude(between) >= reach * reach) continue;

                    lastClash[pair] = Now;
                    Vec2 mid = me.body.position + between * (Fix)0.5f;
                    Vec2 dir = Vec2.SqrMagnitude(between) > (Fix)0.0001f ? Vec2.Normalized(between) : Vec2.right;
                    Push(me, -dir);
                    Push(theirs, dir);
                    BlackHoleBombLifetime.SpawnWhiteHole(mid, ClashWhiteHoleSeconds);
                    return;
                }
            }
        }

        private static void Push(PlayerCollision col, Vec2 dir)
        {
            if (col.physics != null && col.physics.IsGrounded()) col.physics.UnGround(true, false);
            // A little upward too, so they actually leave the ground.
            Vec2 v = Vec2.Normalized(dir + Vec2.up * (Fix)0.25f) * ClashPushSpeed;
            col.body.selfImposedVelocity = Vec2.zero;
            col.body.externalVelocity = v;
        }

        internal static Fix Radius(PlayerCollision col)
        {
            Fix r = col.physics != null ? col.physics.radius : Fix.One;
            return r > Fix.Zero ? r : Fix.One;
        }

        internal static void ClearAll()
        {
            invincible.Clear();
            lastClash.Clear();
            speedUntil.Clear();
            speedFactor.Clear();
        }
    }

    /// <summary>Keeps track of every bopple body (players and their clones).</summary>
    internal static class SlimeRegistry
    {
        private static readonly List<SlimeController> all = new List<SlimeController>();

        internal static void Add(SlimeController sc)
        {
            all.RemoveAll(s => s == null || s.IsDestroyed);
            all.Add(sc);
        }

        public static IEnumerable<SlimeController> Of(int playerId)
        {
            for (int i = 0; i < all.Count; i++)
            {
                SlimeController sc = all[i];
                if (sc != null && !sc.IsDestroyed && sc.playerNumber == playerId) yield return sc;
            }
        }

        /// <summary>The body each of the player's bopples is in right now (its slime, or an ability form).</summary>
        public static List<PlayerCollision> ActiveCollisions(int playerId)
        {
            var list = new List<PlayerCollision>();
            foreach (SlimeController sc in Of(playerId))
            {
                PlayerCollision col = sc.GetActivePlayerCollision();
                if (col != null && !col.IsDestroyed && col.body != null && col.gameObject.activeInHierarchy) list.Add(col);
            }
            return list;
        }
    }

    /// <summary>Added to the four abilities: starts their effect when used.</summary>
    public class EffectCaster : MonoBehaviour
    {
        public PlayerEffects.Kind kind;
        private InstantAbility instant;

        private void Awake()
        {
            instant = GetComponent<InstantAbility>();
            if (instant.funcOnEnter == null) instant.funcOnEnter = new UnityEngine.Events.UnityEvent();
            instant.funcOnEnter.AddListener(Cast);
        }

        private void Cast() => PlayerEffects.Begin(kind, instant.playerInfo.playerId);
    }

    // ------------------------------------------------------------------ hooks

    [HarmonyPatch(typeof(SlimeController), "Awake")]
    internal static class SlimeController_Awake_RegistryPatch
    {
        [HarmonyPostfix]
        private static void Postfix(SlimeController __instance) => SlimeRegistry.Add(__instance);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.UpdatePlayer))]
    internal static class Player_UpdatePlayer_EffectsPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Player __instance)
        {
            try { PlayerEffects.Tick(__instance); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("effectsTick", "Ability effect error: " + e); }
        }
    }

    /// <summary>Invincible: can't be killed.</summary>
    [HarmonyPatch(typeof(PlayerCollision), nameof(PlayerCollision.IsInvulnerable), MethodType.Getter)]
    internal static class PlayerCollision_IsInvulnerable_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerCollision __instance, ref bool __result)
        {
            if (__result || __instance.playerIdHolder == null || InvincibleGuard.FallingOut > 0) return;
            if (PlayerEffects.IsInvincible(__instance.playerIdHolder.GetPlayerId())) __result = true;
        }
    }

    /// <summary>
    /// Invincible also blocks the kills that normally ignore protection (black holes, being
    /// crushed, Incinerate...). The only exception is falling in the water or off the map,
    /// which the game handles in DestroyIfOutsideSceneBounds.selfDestruct.
    /// </summary>
    internal static class InvincibleGuard
    {
        /// <summary>More than 0 while the game is killing someone for leaving the map.</summary>
        internal static int FallingOut;
    }

    [HarmonyPatch(typeof(DestroyIfOutsideSceneBounds), nameof(DestroyIfOutsideSceneBounds.selfDestruct))]
    internal static class DestroyIfOutsideSceneBounds_selfDestruct_Patch
    {
        [HarmonyPrefix]
        private static void Prefix() => InvincibleGuard.FallingOut++;

        [HarmonyFinalizer]
        private static System.Exception Finalizer(System.Exception __exception)
        {
            InvincibleGuard.FallingOut--;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(PlayerCollision), nameof(PlayerCollision.killPlayer))]
    internal static class PlayerCollision_killPlayer_InvinciblePatch
    {
        [HarmonyPrefix]
        private static void Prefix(PlayerCollision __instance, ref bool ignoreInvulnerability)
        {
            if (!ignoreInvulnerability || InvincibleGuard.FallingOut > 0 || __instance.playerIdHolder == null) return;
            if (PlayerEffects.IsInvincible(__instance.playerIdHolder.GetPlayerId())) ignoreInvulnerability = false;
        }
    }

    /// <summary>Speed Up / Slow Down: a player's own clock runs faster or slower.</summary>
    [HarmonyPatch(typeof(GameTime), nameof(GameTime.FixedDeltaTime), typeof(int), typeof(Fix))]
    internal static class GameTime_FixedDeltaTime_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(int id, ref Fix __result)
        {
            Fix f = PlayerEffects.TimeFactor(id);
            if (f != Fix.One) __result *= f;
        }
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_EffectsPatch
    {
        [HarmonyPostfix]
        private static void Postfix() => PlayerEffects.ClearAll();
    }

    // ------------------------------------------------------------------ visuals

    /// <summary>A ring around an affected player (red spiky for Invincible, orange for Flame, green for Speed Up, blue for Slow Down). Visual only.</summary>
    public class StatusVisual : MonoBehaviour
    {
        private int playerId;
        private PlayerEffects.Kind kind;
        private float seconds, age;
        private LineRenderer ring;

        private static void Hide(int playerId, PlayerEffects.Kind kind)
        {
            foreach (StatusVisual v in FindObjectsOfType<StatusVisual>())
                if (v.playerId == playerId && v.kind == kind) Destroy(v.gameObject);
        }

        /// <summary>Removes the Speed Up / Slow Down ring from a player.</summary>
        public static void Hide(int playerId)
        {
            foreach (StatusVisual v in FindObjectsOfType<StatusVisual>())
                if (v.playerId == playerId && (v.kind == PlayerEffects.Kind.SpeedUp || v.kind == PlayerEffects.Kind.SlowDown))
                    Destroy(v.gameObject);
        }

        public static void Show(int playerId, PlayerEffects.Kind kind, Fix duration)
        {
            Hide(playerId, kind);
            var go = new GameObject("EffectRing_" + kind + "_" + playerId);
            var v = go.AddComponent<StatusVisual>();
            v.playerId = playerId;
            v.kind = kind;
            v.seconds = (float)duration;
            v.ring = go.AddComponent<LineRenderer>();
            v.ring.useWorldSpace = false;
            v.ring.loop = true;
            v.ring.positionCount = 36;
            v.ring.widthMultiplier = 0.16f;
            v.ring.material = new Material(Shader.Find("Sprites/Default"));
            v.ring.sortingOrder = 60;
            Color c = kind == PlayerEffects.Kind.Invincible ? new Color(1f, 0.2f, 0.2f)
                    : kind == PlayerEffects.Kind.Flame ? new Color(1f, 0.55f, 0.1f)
                    : kind == PlayerEffects.Kind.SpeedUp ? new Color(0.3f, 1f, 0.4f)
                    : new Color(1f, 0.55f, 0.1f);
            v.ring.startColor = v.ring.endColor = c;
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            Player p = PlayerHandler.Get()?.GetPlayer(playerId);
            if (p == null || !p.IsAlive || age > seconds)
            {
                Destroy(gameObject);
                return;
            }
            transform.position = new Vector3((float)p.Position.x, (float)p.Position.y, 0f);
            float scale = Mathf.Max(0.5f, (float)p.Scale);
            float spinSpeed = kind == PlayerEffects.Kind.SlowDown ? 40f : kind == PlayerEffects.Kind.SpeedUp ? 600f : 200f;
            float spin = age * spinSpeed * Mathf.Deg2Rad;
            float r = 1.5f * scale + 0.12f * Mathf.Sin(age * 12f);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i / (float)ring.positionCount * Mathf.PI * 2f + spin;
                float rr = r;
                if (kind == PlayerEffects.Kind.Invincible) rr *= i % 2 == 0 ? 1.18f : 0.92f;   // spikes
                if (kind == PlayerEffects.Kind.Flame) rr *= 1f + 0.12f * Mathf.Sin(i * 1.7f + age * 15f);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0f));
            }
            // Blink near the end.
            bool blink = seconds - age < 1f && Mathf.Repeat(age * 8f, 1f) < 0.5f;
            ring.enabled = !blink;
        }
    }

    /// <summary>Invincible: stars in the bopple's own colour circling around it. Visual only.</summary>
    public class StarsVisual : MonoBehaviour
    {
        private const int Count = 6;
        private static Sprite star;
        private int playerId;
        private float seconds, age;
        private readonly SpriteRenderer[] stars = new SpriteRenderer[Count];

        public static void Show(int playerId, Fix duration)
        {
            if (star == null) star = IconPainter.PaintStar(1.3f);
            var go = new GameObject("InvincibleStars_" + playerId);
            var v = go.AddComponent<StarsVisual>();
            v.playerId = playerId;
            v.seconds = (float)duration;
            for (int i = 0; i < Count; i++)
            {
                var s = new GameObject("Star");
                s.transform.SetParent(go.transform, false);
                v.stars[i] = s.AddComponent<SpriteRenderer>();
                v.stars[i].sprite = star;
                v.stars[i].sortingOrder = 60;
            }
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            Player p = PlayerHandler.Get()?.GetPlayer(playerId);
            if (p == null || !p.IsAlive || age > seconds)
            {
                Destroy(gameObject);
                return;
            }
            transform.position = new Vector3((float)p.Position.x, (float)p.Position.y, 0f);

            // The bopple's own colour (follows the colour picker, rainbow included).
            Color colour = Color.white;
            Material m = p.Color;
            if (m != null) colour = m.GetColor(BoppleColors.MainColour);
            colour = Color.Lerp(colour, Color.white, 0.15f);
            colour.a = 1f;
            bool blink = seconds - age < 1f && Mathf.Repeat(age * 8f, 1f) < 0.5f;

            float scale = Mathf.Max(0.5f, (float)p.Scale);
            for (int i = 0; i < Count; i++)
            {
                float a = age * 3f + i * Mathf.PI * 2f / Count;
                float r = 2.1f * scale;
                stars[i].transform.localPosition = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.85f, 0f);
                stars[i].transform.localRotation = Quaternion.Euler(0f, 0f, age * 200f + i * 30f);
                float pulse = 0.85f + 0.2f * Mathf.Sin(age * 9f + i);
                stars[i].transform.localScale = Vector3.one * pulse * scale;
                stars[i].color = colour;
                stars[i].enabled = !blink;
            }
        }
    }
}
