using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Flame: you jump up and cast (like Time Stop, but without its dark and orange glow), then
    /// every bit of slime trail you've left this round bursts into big flames for 1 second,
    /// killing anyone touching them. Trail that someone else has since walked over (and so
    /// painted in their colour) doesn't burn.
    ///
    /// The game's slime trail is only a picture, so this keeps its own copy of the trail inside
    /// the synced simulation: small cells along each platform's surface, each remembering who
    /// slimed it last. Cells are stored relative to their platform so they move with it.
    /// </summary>
    public static class FlameBurst
    {
        /// <summary>How long the flames burn.</summary>
        public static readonly Fix BurnSeconds = Fix.One;

        /// <summary>How close to a burning cell you have to be to catch fire (added to your own size).</summary>
        public static readonly Fix BurnReach = (Fix)0.8f;

        /// <summary>Size of one trail cell.</summary>
        private static readonly Fix CellSize = (Fix)0.5f;

        private static Fix Now => Updater.SimTimeSinceLevelLoaded;

        private class GroundTrail
        {
            public StickyRoundedRectangle ground;
            public readonly Dictionary<long, int> owner = new Dictionary<long, int>();
            public readonly Dictionary<long, Vec2> normal = new Dictionary<long, Vec2>(); // which way the surface faces there (platform's frame)
            public readonly List<long> order = new List<long>(); // first-slimed order, the same on every computer
        }

        public struct Burning
        {
            public StickyRoundedRectangle ground;
            public Vec2 local;
            public Vec2 localNormal;
            public int owner;
            public int team;
        }

        private static readonly List<GroundTrail> trails = new List<GroundTrail>();
        private static readonly Dictionary<StickyRoundedRectangle, GroundTrail> trailOf = new Dictionary<StickyRoundedRectangle, GroundTrail>();
        private static readonly Dictionary<SlimeController, Vec2> lastContact = new Dictionary<SlimeController, Vec2>();
        private static readonly Dictionary<SlimeController, StickyRoundedRectangle> lastGround = new Dictionary<SlimeController, StickyRoundedRectangle>();

        private static readonly List<Burning> burning = new List<Burning>();
        private static Fix burnUntil;

        // ------------------------------------------------------------ the trail

        /// <summary>Paints this player's trail where their bopples touch the ground (every tick).</summary>
        internal static void Record(Player p)
        {
            foreach (SlimeController sc in SlimeRegistry.Of(p.Id))
            {
                if (sc == null || sc.IsDestroyed || !sc.isActiveAndEnabled || !sc.HasSpawned) { Forget(sc); continue; }
                PlayerPhysics phys = sc.playerPhysics;
                StickyRoundedRectangle ground = phys != null ? phys.attachedGround : null;
                if (phys == null || !phys.IsGrounded() || ground == null || ground.IsDestroyed || ground.groundBody == null) { Forget(sc); continue; }

                Fix radius = phys.radius > Fix.Zero ? phys.radius : Fix.One;
                Vec2 normal = ground.currentNormal(sc.body);
                Vec2 contact = ToLocal(ground, sc.body.position - normal * radius);
                Vec2 localNormal = Vec2.Normalized(ToLocalDir(ground, normal));
                Vec2 tangent = new Vec2(-localNormal.y, localNormal.x);

                GroundTrail trail = TrailFor(ground);
                // The trail is about as wide as the bopple.
                Fix half = radius * (Fix)0.8f;
                PaintAlong(trail, contact - tangent * half, contact + tangent * half, p.Id, localNormal);
                // Fill the gap since last tick, if they moved fast.
                if (lastGround.TryGetValue(sc, out StickyRoundedRectangle g) && g == ground && lastContact.TryGetValue(sc, out Vec2 before)
                    && Vec2.SqrMagnitude(contact - before) < (Fix)36L)
                {
                    PaintAlong(trail, before, contact, p.Id, localNormal);
                }
                lastGround[sc] = ground;
                lastContact[sc] = contact;
            }
        }

        private static void Forget(SlimeController sc)
        {
            if (sc == null) return;
            lastGround.Remove(sc);
            lastContact.Remove(sc);
        }

        private static GroundTrail TrailFor(StickyRoundedRectangle ground)
        {
            if (!trailOf.TryGetValue(ground, out GroundTrail t))
            {
                t = new GroundTrail { ground = ground };
                trailOf[ground] = t;
                trails.Add(t);
            }
            return t;
        }

        private static void PaintAlong(GroundTrail trail, Vec2 from, Vec2 to, int playerId, Vec2 localNormal)
        {
            Fix length = Vec2.Distance(from, to);
            int steps = (int)(long)Fix.Floor(length / CellSize) + 1;
            if (steps > 40) steps = 40;
            for (int i = 0; i <= steps; i++)
            {
                Vec2 at = from + (to - from) * ((Fix)(long)i / (Fix)(long)steps);
                long key = Key(at);
                if (!trail.owner.ContainsKey(key)) trail.order.Add(key);
                trail.owner[key] = playerId;
                trail.normal[key] = localNormal;
            }
        }

        private static long Key(Vec2 local)
        {
            long cx = (long)Fix.Floor(local.x / CellSize + (Fix)0.5f);
            long cy = (long)Fix.Floor(local.y / CellSize + (Fix)0.5f);
            return (cx << 32) ^ (cy & 0xffffffffL);
        }

        private static Vec2 CellCentre(long key)
        {
            int cx = (int)(key >> 32);
            int cy = (int)(key & 0xffffffffL);
            return new Vec2((Fix)(long)cx * CellSize, (Fix)(long)cy * CellSize);
        }

        private static Vec2 ToLocal(StickyRoundedRectangle ground, Vec2 world)
        {
            BoplBody b = ground.groundBody;
            Vec2 rel = world - b.position;
            return new Vec2(Vec2.Dot(rel, b.right), Vec2.Dot(rel, b.up));
        }

        private static Vec2 ToLocalDir(StickyRoundedRectangle ground, Vec2 dir)
        {
            BoplBody b = ground.groundBody;
            return new Vec2(Vec2.Dot(dir, b.right), Vec2.Dot(dir, b.up));
        }

        internal static Vec2 ToWorld(StickyRoundedRectangle ground, Vec2 local)
        {
            BoplBody b = ground.groundBody;
            return b.position + b.right * local.x + b.up * local.y;
        }

        // ------------------------------------------------------------ the burst

        /// <summary>The cast is done: all of the caster's trail goes up in flames.</summary>
        internal static void Burst(int casterId)
        {
            Player caster = PlayerHandler.Get()?.GetPlayer(casterId);
            if (caster == null) return;

            var visuals = new List<Burning>();
            foreach (GroundTrail t in trails)
            {
                if (t.ground == null || t.ground.IsDestroyed || t.ground.groundBody == null) continue;
                foreach (long key in t.order)
                {
                    if (t.owner[key] != casterId) continue;
                    var b = new Burning { ground = t.ground, local = CellCentre(key), localNormal = t.normal[key], owner = casterId, team = caster.Team };
                    burning.Add(b);
                    visuals.Add(b);
                }
            }
            burnUntil = Now + BurnSeconds;
            AudioManager.Get()?.Play("smokeBombExplosion");
            AudioManager.Get()?.Play("startEngine");
            BurstFireVisual.Spawn(visuals, (float)BurnSeconds);
        }

        /// <summary>Every tick, per player: catching fire, and painting the trail.</summary>
        internal static void Tick(Player p)
        {
            if (burning.Count > 0 && Now >= burnUntil) burning.Clear();
            if (!p.IsAlive) return;

            Record(p);

            if (burning.Count == 0) return;
            foreach (PlayerCollision col in SlimeRegistry.ActiveCollisions(p.Id))
            {
                Vec2 pos = col.body.position;
                Fix reach = PlayerEffects.Radius(col) + BurnReach;
                Fix reach2 = reach * reach;
                for (int i = 0; i < burning.Count; i++)
                {
                    Burning b = burning[i];
                    if (b.owner == p.Id || b.team == p.Team) continue;
                    if (b.ground == null || b.ground.IsDestroyed) continue;
                    if (Vec2.SqrMagnitude(ToWorld(b.ground, b.local) - pos) < reach2)
                    {
                        col.killPlayer(b.owner, spawnEffect: true, ignoreInvulnerability: false, CauseOfDeath.Other);
                        break;
                    }
                }
            }
        }

        internal static void ClearAll()
        {
            trails.Clear();
            trailOf.Clear();
            lastContact.Clear();
            lastGround.Clear();
            burning.Clear();
        }
    }

    /// <summary>What the Flame casts: sets the trail alight once, then removes itself.</summary>
    public class FlameBurstSpell : MonoUpdatable, IPlayerIdHolder
    {
        private int casterId = -1;
        private bool done;

        public void Awake() => Updater.RegisterUpdatable(this);

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime)
        {
            if (done) return;
            done = true;
            FlameBurst.Burst(casterId);
            Updater.DestroyFix(gameObject);
        }

        public void SetPlayerId(int id) => casterId = id;
        public int GetPlayerId() => casterId;
        public Material GetPlayerMaterial() => PlayerHandler.Get()?.GetPlayer(casterId)?.Color;
    }

    /// <summary>
    /// On the Flame caster (a copy of Time Stop): marks it, and holds the little jump at the start.
    /// </summary>
    public class FlameCastLook : MonoBehaviour
    {
        /// <summary>How fast you shoot up at the start, and for how long (you rise about 4 units).</summary>
        public static readonly Fix JumpSpeed = (Fix)20L;
        public static readonly Fix JumpTime = (Fix)0.4f;

        /// <summary>Time spent in the air since the cast started (in the synced simulation).</summary>
        internal Fix airTime;
    }

    [HarmonyPatch(typeof(CastSpell), nameof(CastSpell.OnEnterAbility))]
    internal static class CastSpell_OnEnterAbility_FlamePatch
    {
        [HarmonyPostfix]
        private static void Postfix(CastSpell __instance)
        {
            FlameCastLook look = __instance.GetComponent<FlameCastLook>();
            if (look != null) look.airTime = Fix.Zero;
        }
    }

    [HarmonyPatch(typeof(CastSpell), nameof(CastSpell.UpdateSim))]
    internal static class CastSpell_UpdateSim_FlamePatch
    {
        /// <summary>While true, the game thinks the ability button is held (so the Flame can't be cancelled by letting go).</summary>
        internal static bool holdButton;

        [HarmonyPrefix]
        private static void Prefix(CastSpell __instance, out FlameCastLook __state)
        {
            __state = __instance.GetComponent<FlameCastLook>();
            if (__state != null) holdButton = true;
        }

        [HarmonyPostfix]
        private static void Postfix(CastSpell __instance, Fix simDeltaTime, FlameCastLook __state)
        {
            if (__state == null || __instance.physics == null || __instance.body == null) return;
            if (__instance.physics.IsGrounded() || __instance.isCastingSpell) return;
            Fix dt = GameTime.FixedDeltaTime(__instance.playerInfo.playerId, simDeltaTime);
            if (__state.airTime < FlameCastLook.JumpTime)
            {
                // Jump up, slowing down towards the top.
                Fix t = __state.airTime / FlameCastLook.JumpTime;
                Fix speed = FlameCastLook.JumpSpeed * (Fix.One - t);
                __instance.body.position = __instance.body.position + Vec2.up * (speed * dt);
            }
            __state.airTime += dt;
        }

        [HarmonyFinalizer]
        private static System.Exception Finalizer(System.Exception __exception)
        {
            holdButton = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.AbilityButtonIsDown))]
    internal static class Player_AbilityButtonIsDown_FlamePatch
    {
        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if (CastSpell_UpdateSim_FlamePatch.holdButton) __result = true;
        }
    }

    /// <summary>
    /// On the Flame and Incinerate casters: when the cast ends, don't leave Time Stop's black
    /// bubble behind (it showed as a split-second black screen). Visual only.
    /// </summary>
    public class QuietAuraExit : MonoBehaviour { }

    /// <summary>No dark bubble left behind when the Flame's or Incinerate's cast ends.</summary>
    [HarmonyPatch(typeof(DarknessAura), nameof(DarknessAura.ExitEffect))]
    internal static class DarknessAura_ExitEffect_FlamePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(DarknessAura __instance)
        {
            if (__instance.GetComponentInParent<QuietAuraExit>() == null) return true;
            if (__instance.character != null) __instance.character.color = Color.white;
            return false;
        }
    }

    [HarmonyPatch(typeof(DarknessAura), nameof(DarknessAura.CancelEffect))]
    internal static class DarknessAura_CancelEffect_FlamePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(DarknessAura __instance)
        {
            if (__instance.GetComponentInParent<QuietAuraExit>() == null) return true;
            if (__instance.character != null) __instance.character.color = Color.white;
            return false;
        }
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_FlamePatch
    {
        [HarmonyPostfix]
        private static void Postfix() => FlameBurst.ClearAll();
    }

    // ------------------------------------------------------------------ visuals

    /// <summary>Big flames all along the burning trail. Visual only.</summary>
    public class BurstFireVisual : MonoBehaviour
    {
        /// <summary>How big each flame is drawn (game units).</summary>
        private const float FlameSize = 3.2f;
        /// <summary>Flames are drawn about this far apart along the trail.</summary>
        private const float Spacing = 1.0f;
        private const int MaxFlames = 900;

        private static Sprite[] frames;

        private struct Flame
        {
            public SpriteRenderer ren;
            public StickyRoundedRectangle ground;
            public Vec2 local;
            public Vector2 localNormal; // which way is "out of the platform" here, in the platform's own frame
            public float phase;
        }

        private readonly List<Flame> flames = new List<Flame>();
        private float seconds, age;

        public static void Spawn(List<FlameBurst.Burning> cells, float seconds)
        {
            if (cells.Count == 0) return;
            if (frames == null)
            {
                frames = new Sprite[3];
                for (int i = 0; i < 3; i++) frames[i] = IconPainter.PaintFlame(i, FlameSize);
            }
            var go = new GameObject("FlameBurst");
            var v = go.AddComponent<BurstFireVisual>();
            v.seconds = seconds;

            // Thin the cells out so the flames are about Spacing apart.
            var placed = new List<Vector2>();
            foreach (FlameBurst.Burning c in cells)
            {
                if (v.flames.Count >= MaxFlames) break;
                Vec2 w = FlameBurst.ToWorld(c.ground, c.local);
                var wp = new Vector2((float)w.x, (float)w.y);
                bool tooClose = false;
                for (int i = Mathf.Max(0, placed.Count - 40); i < placed.Count; i++)
                    if ((placed[i] - wp).sqrMagnitude < Spacing * Spacing) { tooClose = true; break; }
                if (tooClose) continue;
                placed.Add(wp);

                var f = new GameObject("flame");
                f.transform.SetParent(go.transform, false);
                var ren = f.AddComponent<SpriteRenderer>();
                ren.sprite = frames[v.flames.Count % frames.Length];
                ren.sortingOrder = 45;
                // Point the flame straight out of the surface: up on top, down underneath,
                // sideways on the sides, and in between on the rounded corners.
                var localNormal = new Vector2((float)c.localNormal.x, (float)c.localNormal.y);
                if (localNormal.sqrMagnitude < 0.01f) localNormal = Vector2.up;
                v.flames.Add(new Flame { ren = ren, ground = c.ground, local = c.local, localNormal = localNormal.normalized, phase = v.flames.Count * 0.37f });
            }
            v.Place(0f);
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age > seconds + 0.25f)
            {
                Destroy(gameObject);
                return;
            }
            Place(age);
        }

        private void Place(float t)
        {
            // Pop up fast, roar, then shrink away at the end.
            float grow = Mathf.Clamp01(t / 0.12f);
            float shrink = t > seconds ? 1f - Mathf.Clamp01((t - seconds) / 0.25f) : 1f;
            foreach (Flame f in flames)
            {
                if (f.ren == null) continue;
                if (f.ground == null || f.ground.IsDestroyed || f.ground.groundBody == null)
                {
                    f.ren.enabled = false;
                    continue;
                }
                Vec2 w = FlameBurst.ToWorld(f.ground, f.local);
                float wobble = 1f + 0.12f * Mathf.Sin((t + f.phase) * 22f);
                float s = grow * shrink * wobble;
                // Base on the trail, pointing out of the surface (follows the platform if it turns).
                BoplBody gb = f.ground.groundBody;
                Vector2 right = new Vector2((float)gb.right.x, (float)gb.right.y);
                Vector2 up = new Vector2((float)gb.up.x, (float)gb.up.y);
                Vector2 n = (right * f.localNormal.x + up * f.localNormal.y).normalized;
                if (n.sqrMagnitude < 0.01f) n = Vector2.up;
                Vector2 at = new Vector2((float)w.x, (float)w.y) + n * (FlameSize * 0.42f * s);
                f.ren.transform.position = new Vector3(at.x, at.y, 0f);
                f.ren.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg - 90f);
                f.ren.transform.localScale = new Vector3(s, s, 1f);
                f.ren.sprite = frames[(int)((t + f.phase) * 12f) % frames.Length];
            }
        }
    }
}
