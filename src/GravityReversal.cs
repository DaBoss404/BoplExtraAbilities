using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Keeps track of which players currently have reversed gravity, and until when.
    ///
    /// Design notes:
    /// - State is stored per PLAYER ID, not per game object. In Bopl Battle a player turns into a
    ///   different object while using many abilities (rock, roll, drill...). Keying by player id
    ///   means the effect follows them through all of those.
    /// - The end time is measured on the game's synced simulation clock, so it lasts exactly
    ///   5 seconds and ends on the same frame for every player online.
    /// - Nothing about the player is changed permanently: we only flip the direction gravity is
    ///   applied while the effect is active. When it ends (or the player dies, or a new round
    ///   starts) gravity is simply applied normally again.
    /// </summary>
    public static class GravityReversal
    {
        public static readonly Fix DurationSeconds = (Fix)5L;

        private static readonly Dictionary<int, Fix> endTimeByPlayer = new Dictionary<int, Fix>();

        public static Fix Now => Updater.SimTimeSinceLevelLoaded;

        /// <summary>Reverse this player's gravity for 5 seconds. Being hit again restarts the 5 seconds.</summary>
        public static void Apply(int playerId)
        {
            endTimeByPlayer[playerId] = Now + DurationSeconds;
            GravityReversalVisual.Show(playerId);
        }

        public static bool IsReversed(int playerId)
        {
            return endTimeByPlayer.TryGetValue(playerId, out Fix end) && Now < end;
        }

        /// <summary>Seconds left (0 if not reversed). Used by the visual effect.</summary>
        public static float SecondsLeft(int playerId)
        {
            if (!endTimeByPlayer.TryGetValue(playerId, out Fix end)) return 0f;
            Fix left = end - Now;
            return left > Fix.Zero ? (float)left : 0f;
        }

        public static void Clear(int playerId) => endTimeByPlayer.Remove(playerId);

        public static void ClearAll() => endTimeByPlayer.Clear();

        /// <summary>Player id of whoever owns this physics object, or -1 if it isn't a player.</summary>
        internal static int OwnerOf(Component c)
        {
            if (c == null) return -1;
            IPlayerIdHolder holder = c.GetComponent<IPlayerIdHolder>();
            if (holder != null) return holder.GetPlayerId();
            // Other forms a bopple can be in (gun, ability shapes, hitbox parts).
            PlayerCollision col = c.GetComponent<PlayerCollision>() ?? c.GetComponentInParent<PlayerCollision>();
            if (col != null && col.playerIdHolder != null) return col.playerIdHolder.GetPlayerId();
            holder = c.GetComponentInParent<IPlayerIdHolder>();
            if (holder != null) return holder.GetPlayerId();
            Ability ability = c.GetComponentInParent<Ability>();
            if (ability != null) return ability.GetPlayerInfo().playerId;
            return -1;
        }
    }

    // ---------------------------------------------------------------------------------
    // Gravity patches
    // ---------------------------------------------------------------------------------

    /// <summary>
    /// Normal slime movement: the game calls AddGravityFactor every frame the player is in the air.
    /// While reversed, we apply the same amount of gravity pointing UP instead of down.
    /// </summary>
    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.AddGravityFactor))]
    internal static class PlayerPhysics_AddGravityFactor_Patch
    {
        [HarmonyPrefix]
        private static bool Prefix(PlayerPhysics __instance)
        {
            int id = GravityReversal.OwnerOf(__instance);
            if (id < 0 || !GravityReversal.IsReversed(id) || __instance.body == null) return true; // run the game's normal code

            Fix strength = Constants.isSpaceLevel ? __instance.gravity_modifier * (Fix)0.5f : __instance.gravity_modifier;
            Fix accel = __instance.gravity_accel * strength;

            Vec2 v = __instance.body.selfImposedVelocity;
            // Upward pull...
            v = new Vec2(v.x, v.y + accel);
            // ...with the same air-drag/terminal-speed behaviour the game uses when falling.
            if (__instance.gravity_maxFallSpeed > Fix.Zero)
            {
                Fix drag = accel / __instance.gravity_maxFallSpeed;
                v = new Vec2(v.x, v.y - drag * v.y);
            }
            __instance.body.selfImposedVelocity = v;
            return false; // skip the normal downward gravity
        }
    }

    /// <summary>
    /// Some ability forms use the separate Gravity component instead. Mirror it while reversed.
    /// </summary>
    [HarmonyPatch(typeof(Gravity), nameof(Gravity.UpdateSim))]
    internal static class Gravity_UpdateSim_Patch
    {
        [HarmonyPrefix]
        private static bool Prefix(Gravity __instance)
        {
            int id = GravityReversal.OwnerOf(__instance);
            if (id < 0 || !GravityReversal.IsReversed(id) || __instance.body == null) return true;

            Vec2 v = __instance.body.selfImposedVelocity;
            Fix y = v.y;
            if (y < __instance.maxFallSpeed) y += __instance.accel * __instance.modifier;
            if (y > __instance.maxFallSpeed) y = __instance.maxFallSpeed;
            __instance.body.selfImposedVelocity = new Vec2(v.x, y);
            return false;
        }
    }

    /// <summary>A player who dies loses the effect immediately.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.Kill))]
    internal static class Player_Kill_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(Player __instance)
        {
            if (__instance != null && !__instance.IsAlive) GravityReversal.Clear(__instance.Id);
        }
    }

    /// <summary>New round / new level: nobody is reversed.</summary>
    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_Patch
    {
        [HarmonyPostfix]
        private static void Postfix() => GravityReversal.ClearAll();
    }

    // ---------------------------------------------------------------------------------
    // Visual: a spinning purple ring with an "up" arrow around an affected player.
    // Purely cosmetic (runs in Unity's normal Update), so it can't cause online desyncs.
    // ---------------------------------------------------------------------------------

    public class GravityReversalVisual : MonoBehaviour
    {
        private static readonly Dictionary<int, GravityReversalVisual> active = new Dictionary<int, GravityReversalVisual>();
        internal static readonly Color Purple = new Color(0.72f, 0.38f, 1f, 1f);

        private int playerId;
        private LineRenderer ring;
        private LineRenderer arrow;
        private float spin;

        public static void Show(int playerId)
        {
            if (active.TryGetValue(playerId, out GravityReversalVisual v) && v != null) return; // already showing
            GameObject go = new GameObject("GravityReversalVisual_" + playerId);
            v = go.AddComponent<GravityReversalVisual>();
            v.playerId = playerId;
            active[playerId] = v;
        }

        private void Awake()
        {
            ring = MakeLine("Ring", 0.12f, 33, true);
            arrow = MakeLine("Arrow", 0.12f, 5, false);
        }

        private LineRenderer MakeLine(string name, float width, int points, bool loop)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(transform, false);
            LineRenderer lr = child.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = loop;
            lr.positionCount = points;
            lr.widthMultiplier = width;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = lr.endColor = Purple;
            lr.sortingOrder = 50;
            return lr;
        }

        private void Update()
        {
            Player p = PlayerHandler.Get()?.GetPlayer(playerId);
            float left = GravityReversal.SecondsLeft(playerId);
            if (p == null || !p.IsAlive || left <= 0f)
            {
                active.Remove(playerId);
                Destroy(gameObject);
                return;
            }

            transform.position = new Vector3((float)p.Position.x, (float)p.Position.y, 0f);

            // Spinning, slightly wobbly ring. Blinks during the last 2 seconds as a warning.
            spin += Time.deltaTime * 180f;
            float radius = 2.2f + 0.15f * Mathf.Sin(Time.time * 6f);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = (i / (float)ring.positionCount) * Mathf.PI * 2f + spin * Mathf.Deg2Rad;
                float r = radius * (i % 2 == 0 ? 1f : 0.93f);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }

            // Upward arrow above the player.
            float bob = 0.2f * Mathf.Sin(Time.time * 5f);
            arrow.SetPosition(0, new Vector3(0f, 2.6f + bob, 0f));
            arrow.SetPosition(1, new Vector3(0f, 4.0f + bob, 0f));
            arrow.SetPosition(2, new Vector3(-0.5f, 3.5f + bob, 0f));
            arrow.SetPosition(3, new Vector3(0f, 4.0f + bob, 0f));
            arrow.SetPosition(4, new Vector3(0.5f, 3.5f + bob, 0f));

            bool visible = left > 2f || Mathf.Repeat(Time.time * 6f, 1f) > 0.35f;
            ring.enabled = arrow.enabled = visible;
        }
    }
}
