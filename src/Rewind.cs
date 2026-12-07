using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Rewind: press the button and you start flashing. A marker shows where you were 3 seconds ago,
    /// and after a short moment you're put back there.
    ///
    /// Every player's position is remembered on every game tick (inside the synced simulation),
    /// and the move happens on a fixed tick too, so it's identical for everyone online.
    /// </summary>
    public static class Rewind
    {
        /// <summary>How far back in time you go.</summary>
        public static readonly Fix SecondsBack = (Fix)3L;

        /// <summary>How long you flash before being moved.</summary>
        public static readonly Fix FlashSeconds = (Fix)0.75f;

        /// <summary>If you're in another ability form when the flash ends, wait up to this long for you to come out of it.</summary>
        public static readonly Fix MaxExtraWait = (Fix)2L;

        private const int HistoryLength = 300; // ticks kept per player (5 s at 60 ticks/s)

        private class History
        {
            public readonly Fix[] time = new Fix[HistoryLength];
            public readonly Vec2[] pos = new Vec2[HistoryLength];
            public int count, next;
        }

        private class Pending
        {
            public Fix startTime;
            public Vec2 target;
            public SlimeController slime;
        }

        private static readonly Dictionary<int, History> histories = new Dictionary<int, History>();
        private static readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();

        public static Fix Now => Updater.SimTimeSinceLevelLoaded;

        public static void Record(Player p)
        {
            if (p == null || !p.IsAlive) return;
            if (!histories.TryGetValue(p.Id, out History h)) histories[p.Id] = h = new History();
            h.time[h.next] = Now;
            h.pos[h.next] = p.Position;
            h.next = (h.next + 1) % HistoryLength;
            if (h.count < HistoryLength) h.count++;
        }

        /// <summary>Where the player was <see cref="SecondsBack"/> ago (or as far back as we know).</summary>
        public static bool PositionAgo(int playerId, out Vec2 position)
        {
            position = Vec2.zero;
            if (!histories.TryGetValue(playerId, out History h) || h.count == 0) return false;
            Fix wanted = Now - SecondsBack;
            // Walk back from the newest entry to the first one at or before the wanted time.
            for (int k = 1; k <= h.count; k++)
            {
                int i = (h.next - k + HistoryLength) % HistoryLength;
                position = h.pos[i];
                if (h.time[i] <= wanted) break;
            }
            return true;
        }

        public static void Begin(int playerId, SlimeController slime)
        {
            if (!PositionAgo(playerId, out Vec2 target)) return;
            pending[playerId] = new Pending { startTime = Now, target = target, slime = slime };
            AudioManager.Get()?.Play("swapIndicator");
            RewindVisual.Show(playerId, target, slime);
        }

        public static bool IsRewinding(int playerId) => pending.ContainsKey(playerId);

        public static float FlashProgress(int playerId)
        {
            if (!pending.TryGetValue(playerId, out Pending p)) return 1f;
            return Mathf.Clamp01((float)((Now - p.startTime) / FlashSeconds));
        }

        /// <summary>Runs every tick for each player, after the game has updated them.</summary>
        internal static void Tick(Player p)
        {
            Record(p);
            if (!pending.TryGetValue(p.Id, out Pending r)) return;

            Fix elapsed = Now - r.startTime;
            if (!p.IsAlive || elapsed > FlashSeconds + MaxExtraWait)
            {
                pending.Remove(p.Id);
                return;
            }
            if (elapsed < FlashSeconds) return;

            SlimeController sc = r.slime;
            if (sc == null || sc.IsDestroyed || !sc.isActiveAndEnabled) return; // in another ability: wait

            PlayerBody body = sc.GetComponent<PlayerBody>();
            PlayerPhysics physics = sc.GetComponent<PlayerPhysics>();
            if (body == null) { pending.Remove(p.Id); return; }

            if (physics != null && physics.IsGrounded()) physics.UnGround(true, false);
            body.selfImposedVelocity = Vec2.zero;
            body.externalVelocity = Vec2.zero;
            body.position = r.target;
            pending.Remove(p.Id);
            AudioManager.Get()?.Play("swap");
        }

        internal static void ClearAll()
        {
            histories.Clear();
            pending.Clear();
        }
    }

    /// <summary>The Rewind ability object: an "instant" ability like the game's Teleport.</summary>
    public class RewindCaster : MonoUpdatable
    {
        private InstantAbility instant;

        public void Awake()
        {
            Updater.RegisterUpdatable(this);
            instant = GetComponent<InstantAbility>();
            if (instant.funcOnEnter == null) instant.funcOnEnter = new UnityEngine.Events.UnityEvent();
            instant.funcOnEnter.AddListener(Cast);
        }

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime) { }

        private void Cast() => Rewind.Begin(instant.playerInfo.playerId, instant.playerInfo.slimeController);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.UpdatePlayer))]
    internal static class Player_UpdatePlayer_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(Player __instance)
        {
            try { Rewind.Tick(__instance); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("rewindTick", "Rewind error: " + e); }
        }
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_RewindPatch
    {
        [HarmonyPostfix]
        private static void Postfix() => Rewind.ClearAll();
    }

    /// <summary>
    /// Visual only: the player flashes (faster and faster), and a see-through copy of them with a
    /// spinning ring marks where they'll reappear.
    /// </summary>
    public class RewindVisual : MonoBehaviour
    {
        private static readonly Color Cyan = new Color(0.35f, 0.95f, 1f, 1f);

        private int playerId;
        private SlimeController slime;
        private SpriteRenderer playerRen;
        private bool playerRenWasEnabled;
        private SpriteRenderer ghost;
        private LineRenderer ring;
        private float age;

        public static void Show(int playerId, Vec2 target, SlimeController slime)
        {
            var go = new GameObject("RewindVisual_" + playerId);
            go.transform.position = new Vector3((float)target.x, (float)target.y, 0f);
            go.AddComponent<RewindVisual>().Setup(playerId, slime);
        }

        private void Setup(int id, SlimeController sc)
        {
            playerId = id;
            slime = sc;
            playerRen = sc != null ? sc.GetPlayerSprite() : null;
            playerRenWasEnabled = playerRen != null && playerRen.enabled;

            if (playerRen != null)
            {
                var g = new GameObject("Ghost");
                g.transform.SetParent(transform, false);
                g.transform.localScale = playerRen.transform.lossyScale;
                ghost = g.AddComponent<SpriteRenderer>();
                ghost.sprite = playerRen.sprite;
                ghost.color = new Color(0.6f, 1f, 1f, 0.45f);
                ghost.sortingLayerID = playerRen.sortingLayerID;
                ghost.sortingOrder = playerRen.sortingOrder - 1;
            }

            var r = new GameObject("Ring");
            r.transform.SetParent(transform, false);
            ring = r.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = 28;
            ring.widthMultiplier = 0.15f;
            ring.material = new Material(Shader.Find("Sprites/Default"));
            ring.startColor = ring.endColor = Cyan;
            ring.sortingOrder = 50;
        }

        private void Update()
        {
            age += Time.deltaTime;
            bool active = Rewind.IsRewinding(playerId);

            if (!active || age > 4f)
            {
                if (playerRen != null) playerRen.enabled = playerRenWasEnabled;
                Destroy(gameObject);
                return;
            }

            // Flash the player, faster as the moment approaches.
            float p = Rewind.FlashProgress(playerId);
            float rate = Mathf.Lerp(6f, 22f, p);
            if (playerRen != null && playerRenWasEnabled)
            {
                playerRen.enabled = Mathf.Repeat(age * rate, 1f) > 0.4f;
            }

            // Marker where they'll reappear.
            float spin = age * 220f * Mathf.Deg2Rad;
            float radius = 1.6f + 0.25f * Mathf.Sin(age * 10f);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i / (float)ring.positionCount * Mathf.PI * 2f + spin;
                float rr = radius * (i % 2 == 0 ? 1f : 0.85f);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0f));
            }
            if (ghost != null)
            {
                Color c = ghost.color;
                c.a = 0.25f + 0.35f * p;
                ghost.color = c;
            }
        }

        private void OnDestroy()
        {
            if (playerRen != null) playerRen.enabled = playerRenWasEnabled;
        }
    }
}
