using BoplFixedMath;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// The Gravity Gun. Pressing the ability button instantly fires a beam in the aim direction.
    /// The first player it reaches has their gravity reversed for 10 seconds.
    ///
    /// The hit check uses the game's own deterministic raycast (DetPhysics), against walls and
    /// players, on the synced simulation tick, so every player online sees the same result.
    /// </summary>
    public class GravityGunCaster : MonoUpdatable
    {
        /// <summary>How far the beam reaches, in game units (the arena is roughly 200 wide).</summary>
        public static readonly Fix Range = (Fix)120L;

        private InstantAbility instant;

        public void Awake()
        {
            Updater.RegisterUpdatable(this);
            instant = GetComponent<InstantAbility>();
            // Listener added in code (not saved in the prefab), so add it on every copy.
            if (instant.funcOnEnter == null) instant.funcOnEnter = new UnityEngine.Events.UnityEvent();
            instant.funcOnEnter.AddListener(Fire);
        }

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime) { }

        private void Fire()
        {
            int shooterId = instant.playerInfo.playerId;
            Player shooter = PlayerHandler.Get()?.GetPlayer(shooterId);
            if (shooter == null) return;

            Vec2 origin = instant.playerInfo.position;
            Vec2 dir = shooter.AimVector();
            if (Vec2.SqrMagnitude(dir) < (Fix)0.01f)
            {
                dir = instant.playerInfo.upVector; // no aim input: shoot "up" from where the slime is standing
            }
            if (Vec2.SqrMagnitude(dir) < (Fix)0.01f) dir = Vec2.up;
            dir = Vec2.Normalized(dir);

            // Start a little outside the shooter so the beam doesn't hit them straight away.
            Fix startOffset = (Fix)2L * shooter.Scale;
            Vec2 start = origin + dir * startOffset;

            FireBeam(start, dir, shooterId, alreadyBounced: false);
        }

        /// <summary>
        /// Fires the gravity beam from <paramref name="start"/>: finds who it hits, flips their gravity,
        /// plays the sounds and shows the beam. Used by both the aimable gun and the instant fallback.
        /// </summary>
        public static void FireBeam(Vec2 start, Vec2 dir, int shooterId, bool alreadyBounced)
        {
            if (Vec2.SqrMagnitude(dir) < (Fix)0.0001f) dir = Vec2.up;
            dir = Vec2.Normalized(dir);

            var points = new System.Collections.Generic.List<Vec2> { start };
            int victimId = Trace(start, dir, shooterId, alreadyBounced ? MaxWaterBounces : 0, points, out PlayerPhysics victimPhysics);

            if (victimId >= 0)
            {
                GravityReversal.Apply(victimId);
                // If they were standing on something, pop them off it so they start falling upward.
                if (victimPhysics != null && victimPhysics.IsGrounded())
                {
                    victimPhysics.UnGround(true, false);
                }
                AudioManager.Get()?.Play("hookshotHitPlayer");
            }

            AudioManager.Get()?.Play("fireRaygun");
            GravityBeamVisual.Spawn(points, victimId >= 0);
        }

        /// <summary>How many times the beam can bounce off the water (the game's own beam bounces once).</summary>
        public const int MaxWaterBounces = 1;

        /// <summary>
        /// Follows the beam: it stops at walls and players, and (except on space levels) bounces off
        /// the water surface like the game's own beam, so it can be used for trick shots, and can hit
        /// the shooter on the way back. Adds each corner to <paramref name="points"/>.
        /// Returns the id of the player hit, or -1.
        /// </summary>
        private static int Trace(Vec2 pos, Vec2 dir, int shooterId, int bounces, System.Collections.Generic.List<Vec2> points, out PlayerPhysics victimPhysics)
        {
            victimPhysics = null;
            int mask = LayerMask.GetMask("wall", "Player", "Ability");
            int wallLayer = LayerMask.NameToLayer("wall");
            Fix remaining = Range;

            while (remaining > Fix.Zero)
            {
                RaycastInformation hit = DetPhysics.Get().RaycastToClosest(pos, dir, remaining, mask);
                bool hitSomething = hit.HitSomething() && hit.nearDist <= remaining;
                Vec2 end = hitSomething ? hit.nearPos : pos + dir * remaining;

                // Does the beam reach the water before (or instead of) hitting something?
                bool canBounce = bounces < MaxWaterBounces
                                 && Constants.leveltype != LevelType.space
                                 && dir.y < Fix.Zero
                                 && Vec2.Dot(dir, Vec2.down) < (Fix)0.997f; // straight down just stops
                if (end.y < Constants.WATER_HEIGHT && dir.y < Fix.Zero)
                {
                    Fix toWater = (Constants.WATER_HEIGHT - pos.y) / dir.y;
                    if (toWater < Fix.Zero) toWater = Fix.Zero;
                    Vec2 surface = pos + dir * toWater;
                    points.Add(surface);
                    if (!canBounce) return -1;

                    remaining -= toWater;
                    dir = new Vec2(dir.x, -dir.y);
                    pos = surface;
                    bounces++;
                    continue;
                }

                points.Add(end);
                if (!hitSomething || hit.pp.fixTrans == null || hit.layer == wallLayer) return -1;

                int id = GravityReversal.OwnerOf(hit.pp.fixTrans);
                // The shooter can only be hit by their own beam after it has bounced.
                if (id < 0 || (id == shooterId && bounces == 0)) return -1;

                victimPhysics = hit.pp.fixTrans.GetComponent<PlayerPhysics>();
                return id;
            }
            return -1;
        }
    }

    /// <summary>
    /// The Gravity Gun as a real gun: plugs into the game's own "turn into a gun and aim" ability
    /// (the one its ray guns use). The game handles transforming, aiming, moving and the firing
    /// animation; when it fires it calls Shoot here, and we fire the gravity beam instead of the
    /// original ray.
    /// </summary>
    public class GravityGunShooter : MonoBehaviour, IGun
    {
        public void Shoot(Vec2 firepoint, Vec2 direction, ref bool hasFired, int playerId, bool alreadyHitWater)
        {
            hasFired = true;
            GravityGunCaster.FireBeam(firepoint, direction, playerId, alreadyHitWater);
        }
    }

    /// <summary>
    /// The visible beam: a bright purple line that flashes and fades out, with a burst ring at
    /// the end when it hits a player. Cosmetic only.
    /// </summary>
    public class GravityBeamVisual : MonoBehaviour
    {
        private const float Lifetime = 0.35f;

        private LineRenderer core;
        private LineRenderer glow;
        private LineRenderer burst;
        private float age;
        private bool hitPlayer;
        private Vector3 end;

        public static void Spawn(System.Collections.Generic.List<Vec2> corners, bool hitPlayer)
        {
            if (corners == null || corners.Count < 2) return;
            var pts = new Vector3[corners.Count];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3((float)corners[i].x, (float)corners[i].y, 0f);

            GameObject go = new GameObject("GravityBeam");
            go.AddComponent<GravityBeamVisual>().Setup(pts, hitPlayer);
        }

        private void Setup(Vector3[] pts, bool hit)
        {
            hitPlayer = hit;
            end = pts[pts.Length - 1];
            glow = MakeLine(1.1f, new Color(0.6f, 0.25f, 1f, 0.35f), 40);
            core = MakeLine(0.35f, new Color(0.95f, 0.85f, 1f, 1f), 41);
            glow.positionCount = core.positionCount = pts.Length;
            glow.SetPositions(pts);
            core.SetPositions(pts);

            if (hitPlayer)
            {
                burst = MakeLine(0.2f, GravityReversalVisual.Purple, 42);
                burst.loop = true;
                burst.positionCount = 24;
            }
        }

        private LineRenderer MakeLine(float width, Color color, int order)
        {
            GameObject child = new GameObject("line");
            child.transform.SetParent(transform, false);
            LineRenderer lr = child.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.widthMultiplier = width;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = lr.endColor = color;
            lr.sortingOrder = order;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 4;
            return lr;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / Lifetime);
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }

            float fade = 1f - t;
            core.widthMultiplier = 0.35f * fade;
            glow.widthMultiplier = 1.1f * (1f + 0.5f * t);
            Color g = glow.startColor;
            g.a = 0.35f * fade;
            glow.startColor = glow.endColor = g;

            if (burst != null)
            {
                float radius = Mathf.Lerp(0.5f, 4f, t);
                for (int i = 0; i < burst.positionCount; i++)
                {
                    float a = i / (float)burst.positionCount * Mathf.PI * 2f;
                    burst.SetPosition(i, end + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius);
                }
                Color c = GravityReversalVisual.Purple;
                c.a = fade;
                burst.startColor = burst.endColor = c;
            }
        }
    }
}
