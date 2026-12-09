using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Four press-and-go abilities (built like the game's Teleport):
    /// - Juggernaut: for 5 seconds you can't be killed, and anyone you run into dies.
    /// - Flame: for 5 seconds your slime trail leaves fire. Each fire burns for 3 seconds,
    ///   and anyone else who touches it dies.
    /// - Speed Up: you're faster for 6 seconds.
    /// - Slow Down: everyone else is slower for 5 seconds.
    ///
    /// Everything that affects the game runs inside its synced simulation with its own
    /// fixed-point numbers, so it's the same for everyone online.
    /// </summary>
    public static class PlayerEffects
    {
        public enum Kind { Juggernaut, Flame, SpeedUp, SlowDown }

        public static readonly Fix JuggernautSeconds = (Fix)5L;
        public static readonly Fix FlameSeconds = (Fix)5L;
        public static readonly Fix FireSeconds = (Fix)3L;
        public static readonly Fix SpeedUpSeconds = (Fix)6L;
        public static readonly Fix SlowDownSeconds = (Fix)5L;

        /// <summary>How much faster/slower (1 = normal).</summary>
        public static readonly Fix SpeedUpFactor = (Fix)1.6f;
        public static readonly Fix SlowDownFactor = (Fix)0.5f;

        /// <summary>Size of each fire (radius), and how far apart they're dropped.</summary>
        public static readonly Fix FireRadius = (Fix)0.9f;
        public static readonly Fix FireSpacing = (Fix)1.1f;

        private static Fix Now => Updater.SimTimeSinceLevelLoaded;

        // playerId -> end time, per effect
        private static readonly Dictionary<int, Fix> juggernaut = new Dictionary<int, Fix>();
        private static readonly Dictionary<int, Fix> flame = new Dictionary<int, Fix>();
        private static readonly Dictionary<int, Fix> speedUntil = new Dictionary<int, Fix>();
        private static readonly Dictionary<int, Fix> speedFactor = new Dictionary<int, Fix>();

        public struct Fire
        {
            public int id;
            public Vec2 pos;
            public Fix until;
            public int owner;
            public int team;
        }

        private static readonly List<Fire> fires = new List<Fire>();
        private static readonly Dictionary<int, Vec2> lastFire = new Dictionary<int, Vec2>();
        private static int nextFireId;

        public static IReadOnlyList<Fire> Fires => fires;

        private static bool Active(Dictionary<int, Fix> d, int id) => d.TryGetValue(id, out Fix until) && Now < until;

        public static bool IsJuggernaut(int id) => Active(juggernaut, id);
        public static bool IsFlaming(int id) => Active(flame, id);

        public static Fix TimeFactor(int id)
            => Active(speedUntil, id) && speedFactor.TryGetValue(id, out Fix f) ? f : Fix.One;

        public static bool FireExists(int fireId)
        {
            for (int i = 0; i < fires.Count; i++) if (fires[i].id == fireId) return true;
            return false;
        }

        /// <summary>Starts an effect (called when the ability is used, inside the synced simulation).</summary>
        public static void Begin(Kind kind, int casterId)
        {
            PlayerHandler handler = PlayerHandler.Get();
            Player caster = handler?.GetPlayer(casterId);
            if (caster == null) return;

            switch (kind)
            {
                case Kind.Juggernaut:
                    juggernaut[casterId] = Now + JuggernautSeconds;
                    StatusVisual.Show(casterId, kind, JuggernautSeconds);
                    AudioManager.Get()?.Play("transform1");
                    break;
                case Kind.Flame:
                    flame[casterId] = Now + FlameSeconds;
                    lastFire.Remove(casterId);
                    StatusVisual.Show(casterId, kind, FlameSeconds);
                    AudioManager.Get()?.Play("startEngine");
                    break;
                case Kind.SpeedUp:
                    speedUntil[casterId] = Now + SpeedUpSeconds;
                    speedFactor[casterId] = SpeedUpFactor;
                    StatusVisual.Show(casterId, kind, SpeedUpSeconds);
                    AudioManager.Get()?.Play("dash");
                    break;
                case Kind.SlowDown:
                    foreach (Player p in handler.PlayerList())
                    {
                        if (p == null || p.Team == caster.Team || !p.IsAlive) continue;
                        speedUntil[p.Id] = Now + SlowDownSeconds;
                        speedFactor[p.Id] = SlowDownFactor;
                        StatusVisual.Show(p.Id, kind, SlowDownSeconds);
                    }
                    AudioManager.Get()?.Play("shrink");
                    break;
            }
        }

        /// <summary>Runs every tick for each player, after the game has updated them.</summary>
        internal static void Tick(Player p)
        {
            if (p == null) return;

            // Burnt-out fires go away.
            for (int i = fires.Count - 1; i >= 0; i--)
                if (Now >= fires[i].until) fires.RemoveAt(i);

            if (!p.IsAlive) return;
            List<PlayerCollision> mine = SlimeRegistry.ActiveCollisions(p.Id);

            // Flame: drop fire along the slime trail (while touching the ground).
            if (IsFlaming(p.Id))
            {
                foreach (SlimeController sc in SlimeRegistry.Of(p.Id))
                {
                    if (!sc.isActiveAndEnabled || sc.playerPhysics == null || !sc.playerPhysics.IsGrounded()) continue;
                    Vec2 at = sc.body.position;
                    if (lastFire.TryGetValue(p.Id, out Vec2 last) && Vec2.Distance(last, at) < FireSpacing) continue;
                    lastFire[p.Id] = at;
                    var fire = new Fire { id = nextFireId++, pos = at, until = Now + FireSeconds, owner = p.Id, team = p.Team };
                    fires.Add(fire);
                    FireVisual.Spawn(fire);
                }
            }

            // Fire: touching someone else's kills you.
            if (fires.Count > 0)
            {
                foreach (PlayerCollision col in mine)
                {
                    Vec2 pos = col.body.position;
                    Fix reach = Radius(col) + FireRadius;
                    for (int i = 0; i < fires.Count; i++)
                    {
                        Fire f = fires[i];
                        if (f.team == p.Team) continue;
                        if (Vec2.SqrMagnitude(f.pos - pos) < reach * reach)
                        {
                            col.killPlayer(f.owner, spawnEffect: true, ignoreInvulnerability: false, CauseOfDeath.Other);
                            break;
                        }
                    }
                }
            }

            // Juggernaut: anyone you run into dies.
            if (IsJuggernaut(p.Id) && mine.Count > 0)
            {
                foreach (Player other in PlayerHandler.Get().PlayerList())
                {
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

        private static Fix Radius(PlayerCollision col)
        {
            Fix r = col.physics != null ? col.physics.radius : Fix.One;
            return r > Fix.Zero ? r : Fix.One;
        }

        internal static void ClearAll()
        {
            juggernaut.Clear();
            flame.Clear();
            speedUntil.Clear();
            speedFactor.Clear();
            fires.Clear();
            lastFire.Clear();
            nextFireId = 0;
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

    /// <summary>Juggernaut: can't be killed.</summary>
    [HarmonyPatch(typeof(PlayerCollision), nameof(PlayerCollision.IsInvulnerable), MethodType.Getter)]
    internal static class PlayerCollision_IsInvulnerable_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerCollision __instance, ref bool __result)
        {
            if (__result || __instance.playerIdHolder == null) return;
            if (PlayerEffects.IsJuggernaut(__instance.playerIdHolder.GetPlayerId())) __result = true;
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

    /// <summary>A ring around an affected player (red spiky for Juggernaut, orange for Flame, green for Speed Up, blue for Slow Down). Visual only.</summary>
    public class StatusVisual : MonoBehaviour
    {
        private int playerId;
        private PlayerEffects.Kind kind;
        private float seconds, age;
        private LineRenderer ring;

        public static void Show(int playerId, PlayerEffects.Kind kind, Fix duration)
        {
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
            Color c = kind == PlayerEffects.Kind.Juggernaut ? new Color(1f, 0.2f, 0.2f)
                    : kind == PlayerEffects.Kind.Flame ? new Color(1f, 0.55f, 0.1f)
                    : kind == PlayerEffects.Kind.SpeedUp ? new Color(0.3f, 1f, 0.4f)
                    : new Color(0.35f, 0.65f, 1f);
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
                if (kind == PlayerEffects.Kind.Juggernaut) rr *= i % 2 == 0 ? 1.18f : 0.92f;   // spikes
                if (kind == PlayerEffects.Kind.Flame) rr *= 1f + 0.12f * Mathf.Sin(i * 1.7f + age * 15f);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0f));
            }
            // Blink near the end.
            bool blink = seconds - age < 1f && Mathf.Repeat(age * 8f, 1f) < 0.5f;
            ring.enabled = !blink;
        }
    }

    /// <summary>One fire on the ground. Visual only; it disappears when the game's fire burns out.</summary>
    public class FireVisual : MonoBehaviour
    {
        private static Sprite[] frames;
        private int fireId;
        private SpriteRenderer ren;
        private float age;

        public static void Spawn(PlayerEffects.Fire fire)
        {
            if (frames == null)
            {
                frames = new Sprite[3];
                for (int i = 0; i < 3; i++) frames[i] = IconPainter.PaintFlame(i, (float)PlayerEffects.FireRadius * 2.4f);
            }
            var go = new GameObject("Fire_" + fire.id);
            go.transform.position = new Vector3((float)fire.pos.x, (float)fire.pos.y + (float)PlayerEffects.FireRadius * 0.6f, 0f);
            var v = go.AddComponent<FireVisual>();
            v.fireId = fire.id;
            v.ren = go.AddComponent<SpriteRenderer>();
            v.ren.sprite = frames[0];
            v.ren.sortingOrder = 40;
            v.age = fire.id * 0.37f; // so neighbouring fires don't flicker in step
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (!PlayerEffects.FireExists(fireId))
            {
                Destroy(gameObject);
                return;
            }
            ren.sprite = frames[(int)(age * 12f) % frames.Length];
            float s = 1f + 0.06f * Mathf.Sin(age * 20f);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
