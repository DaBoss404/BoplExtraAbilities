using BoplFixedMath;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>What a beam does to the player it hits.</summary>
    public enum BeamKind { Gravity, SpeedUp, SlowDown }

    /// <summary>
    /// The Gravity Gun. Pressing the ability button instantly fires a beam in the aim direction.
    /// The first player it reaches has their gravity reversed for 3 seconds (or back to normal, if it was already reversed).
    /// The same beam (in other colours) is used by the Speed Up and Slow Down guns.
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

            FireBeam(start, dir, shooterId, alreadyBounced: false, BeamKind.Gravity);
        }

        /// <summary>What the game's own ray gun can hit (copied from it when the mod starts).</summary>
        internal static int VanillaMask;

        /// <summary>
        /// Fires the gravity beam from <paramref name="start"/>: finds who it hits, flips their gravity,
        /// plays the sounds and shows the beam. Used by both the aimable gun and the instant fallback.
        /// </summary>
        public static void FireBeam(Vec2 start, Vec2 dir, int shooterId, bool alreadyBounced, BeamKind kind)
        {
            if (Vec2.SqrMagnitude(dir) < (Fix)0.0001f) dir = Vec2.up;
            dir = Vec2.Normalized(dir);

            var points = new System.Collections.Generic.List<Vec2> { start };
            int victimId = Trace(start, dir, shooterId, alreadyBounced ? MaxWaterBounces : 0, kind, points, out PlayerPhysics victimPhysics, out bool hitProjectile, out BlackHole hitHole);

            // Black hole <-> white hole.
            if (hitHole != null)
            {
                hitHole.SetMass(-hitHole.GetMass());
                hitProjectile = true;
                AudioManager.Get()?.Play("blackholeNoClap");
            }

            if (victimId >= 0)
            {
                switch (kind)
                {
                    case BeamKind.Gravity:
                        if (GravityReversal.IsReversed(victimId))
                        {
                            // Already upside down: this flips them back to normal (save your teammate!).
                            GravityReversal.Clear(victimId);
                        }
                        else
                        {
                            GravityReversal.Apply(victimId);
                            // If they were standing on something, pop them off it so they start falling upward.
                            if (victimPhysics != null && victimPhysics.IsGrounded()) victimPhysics.UnGround(true, false);
                        }
                        break;
                    case BeamKind.SpeedUp:
                        PlayerEffects.ChangeSpeed(victimId, faster: true);
                        break;
                    case BeamKind.SlowDown:
                        PlayerEffects.ChangeSpeed(victimId, faster: false);
                        break;
                }
                AudioManager.Get()?.Play("hookshotHitPlayer");
            }

            AudioManager.Get()?.Play("fireRaygun");
            if (hitProjectile) AudioManager.Get()?.Play("swap");
            GravityBeamVisual.Spawn(points, victimId >= 0 || hitProjectile, BeamColour(kind));
        }

        /// <summary>Extra width of the beam when checking whether it touches a bopple.</summary>
        private static readonly Fix BeamWidth = (Fix)0.3f;

        /// <summary>
        /// Extra width for catching the shooter on a beam that bounced off the water. Water is
        /// flat, so a bounced beam only comes back near you if you aimed nearly straight down;
        /// this makes "shoot the water below you to hit yourself" easy instead of pixel-perfect.
        /// </summary>
        private static readonly Fix ShooterCatchWidth = (Fix)2.5f;

        /// <summary>
        /// The first bopple (any player, in any form) whose body the straight beam from
        /// <paramref name="pos"/> touches within <paramref name="length"/>. Skips <paramref name="skipId"/>.
        /// Uses only the game's own fixed-point positions, so it's the same for everyone online.
        /// </summary>
        private static int ClosestPlayerOnBeam(Vec2 pos, Vec2 dir, Fix length, int skipId, int wideId, out Fix along, out PlayerPhysics physics)
        {
            along = length;
            physics = null;
            int best = -1;
            PlayerHandler handler = PlayerHandler.Get();
            if (handler == null) return -1;
            foreach (Player p in handler.PlayerList())
            {
                if (p == null || !p.IsAlive || p.Id == skipId) continue;
                foreach (PlayerCollision col in SlimeRegistry.ActiveCollisions(p.Id))
                {
                    Vec2 toCentre = col.body.position - pos;
                    Fix t = Vec2.Dot(toCentre, dir);
                    if (t < Fix.Zero || t > along) continue;
                    Fix r = PlayerEffects.Radius(col) + (p.Id == wideId ? ShooterCatchWidth : BeamWidth);
                    Fix sideways = Vec2.SqrMagnitude(toCentre) - t * t;
                    if (sideways > r * r) continue;
                    along = t;
                    best = p.Id;
                    physics = col.physics;
                }
            }
            return best;
        }

        public static Color BeamColour(BeamKind kind)
            => kind == BeamKind.SpeedUp ? new Color(0.30f, 1f, 0.40f)
             : kind == BeamKind.SlowDown ? new Color(1f, 0.55f, 0.10f)
             : GravityReversalVisual.Purple;

        /// <summary>How many times the beam can bounce off the water (the game's own beam bounces once).</summary>
        public const int MaxWaterBounces = 1;

        /// <summary>
        /// Follows the beam: it stops at walls and players, and (except on space levels) bounces off
        /// the water surface like the game's own beam, so it can be used for trick shots, and can hit
        /// the shooter on the way back. Adds each corner to <paramref name="points"/>.
        /// Returns the id of the player hit, or -1.
        /// </summary>
        private static int Trace(Vec2 pos, Vec2 dir, int shooterId, int bounces, BeamKind kind, System.Collections.Generic.List<Vec2> points, out PlayerPhysics victimPhysics, out bool hitProjectile, out BlackHole hitHole)
        {
            victimPhysics = null;
            hitProjectile = false;
            hitHole = null;
            int mask = LayerMask.GetMask("wall", "Player", "Ability", "Projectile", "item") | VanillaMask;
            int waterLayer = LayerMask.NameToLayer("Water");
            if (waterLayer >= 0) mask &= ~(1 << waterLayer); // we handle the water ourselves
            int wallLayer = LayerMask.NameToLayer("wall");
            Fix remaining = Range;
            int passThroughs = 0;

            while (remaining > Fix.Zero)
            {
                RaycastInformation hit = DetPhysics.Get().RaycastToClosest(pos, dir, remaining, mask);
                bool hitSomething = hit.HitSomething() && hit.nearDist <= remaining;
                Vec2 end = hitSomething ? hit.nearPos : pos + dir * remaining;

                // Check this stretch of the beam against every bopple's actual position. (The
                // game's collision check alone sometimes misses a bopple in gun form, e.g. the
                // shooter when the beam bounces back at them.)
                Fix stretch = hitSomething ? hit.nearDist : remaining;
                if (end.y < Constants.WATER_HEIGHT && dir.y < Fix.Zero)
                {
                    Fix w = (Constants.WATER_HEIGHT - pos.y) / dir.y;
                    if (w < stretch) stretch = w > Fix.Zero ? w : Fix.Zero;
                }
                int touched = ClosestPlayerOnBeam(pos, dir, stretch, bounces == 0 ? shooterId : -1, bounces > 0 ? shooterId : -1, out Fix along, out PlayerPhysics touchedPhysics);
                // The Gravity Gun also flips black holes and white holes.
                if (kind == BeamKind.Gravity)
                {
                    BlackHole hole = HoleRegistry.ClosestOnBeam(pos, dir, touched >= 0 ? along : stretch, out Fix holeAlong);
                    if (hole != null)
                    {
                        points.Add(pos + dir * holeAlong);
                        hitHole = hole;
                        return -1;
                    }
                }
                if (touched >= 0)
                {
                    points.Add(pos + dir * along);
                    victimPhysics = touchedPhysics;
                    return touched;
                }

                // Does the beam reach the water before (or instead of) hitting something?
                bool canBounce = bounces < MaxWaterBounces
                                 && Constants.leveltype != LevelType.space
                                 && dir.y < Fix.Zero; // straight down bounces straight back up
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

                // Projectiles and thrown things: rockets get turned around, everything else falls up.
                BoplBody thing = hit.pp.fixTrans.GetComponent<BoplBody>();
                if (thing != null && hit.pp.fixTrans.GetComponent<PlayerPhysics>() == null && GravityReversal.OwnerOf(hit.pp.fixTrans) < 0)
                {
                    if (kind == BeamKind.Gravity) hitProjectile = ProjectileReversal.Apply(thing);
                    return -1;
                }

                int id = GravityReversal.OwnerOf(hit.pp.fixTrans);
                if (id < 0) return -1;
                // The shooter can only be hit by their own beam after it has bounced:
                // before that, the beam passes through them.
                if (id == shooterId && bounces == 0)
                {
                    if (++passThroughs > 4) return -1;
                    Fix step = hit.nearDist + (Fix)0.3f;
                    remaining -= step;
                    pos = pos + dir * step;
                    points.RemoveAt(points.Count - 1);
                    continue;
                }

                victimPhysics = hit.pp.fixTrans.GetComponent<PlayerPhysics>() ?? hit.pp.fixTrans.GetComponentInParent<PlayerPhysics>();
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
        /// <summary>Which gun this is: Gravity Gun, Speed Up or Slow Down.</summary>
        public BeamKind kind = BeamKind.Gravity;

        public void Shoot(Vec2 firepoint, Vec2 direction, ref bool hasFired, int playerId, bool alreadyHitWater)
        {
            hasFired = true;
            GravityGunCaster.FireBeam(firepoint, direction, playerId, alreadyHitWater, kind);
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

        private Color colour = GravityReversalVisual.Purple;

        public static void Spawn(System.Collections.Generic.List<Vec2> corners, bool hitPlayer, Color colour)
        {
            if (corners == null || corners.Count < 2) return;
            var pts = new Vector3[corners.Count];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3((float)corners[i].x, (float)corners[i].y, 0f);

            GameObject go = new GameObject("GravityBeam");
            var v = go.AddComponent<GravityBeamVisual>();
            v.colour = colour;
            v.Setup(pts, hitPlayer);
        }

        private void Setup(Vector3[] pts, bool hit)
        {
            hitPlayer = hit;
            end = pts[pts.Length - 1];
            glow = MakeLine(1.1f, new Color(colour.r, colour.g, colour.b, 0.35f), 40);
            core = MakeLine(0.35f, Color.Lerp(colour, Color.white, 0.8f), 41);
            glow.positionCount = core.positionCount = pts.Length;
            glow.SetPositions(pts);
            core.SetPositions(pts);

            if (hitPlayer)
            {
                burst = MakeLine(0.2f, colour, 42);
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
                Color c = colour;
                c.a = fade;
                burst.startColor = burst.endColor = c;
            }
        }
    }

    /// <summary>
    /// What the gravity beam does to projectiles and thrown objects (rockets, grenades, arrows...):
    /// - Rockets (which push themselves forward) are turned around and fly back the way they came.
    /// - Everything else has its gravity flipped for good, so it falls up instead of down.
    /// Runs in the synced simulation, so it happens the same way for everyone online.
    /// </summary>
    public static class ProjectileReversal
    {
        public static bool Apply(BoplBody body)
        {
            if (body == null || body.IsDestroyed) return false;

            if (body.GetComponent<Missile>() != null)
            {
                // Point it the other way; its own engine then pushes it back toward the shooter.
                body.up = new Vec2(-body.up.x, -body.up.y);
                body.velocity = new Vec2(-body.velocity.x, -body.velocity.y);
                return true;
            }

            Vec2 v = body.velocity;
            Fix g = LiveGravity(body);
            if (g != Fix.Zero)
            {
                // Flip its gravity for good: from now on it falls UP instead of down.
                SetLiveGravity(body, -g);
            }
            else
            {
                // Not affected by gravity: just send it back.
                body.velocity = new Vec2(-v.x, -v.y);
            }
            return true;
        }
    
        // A thrown object copies its gravity into the physics engine when it is created, so
        // changing BoplBody.gravityScale afterwards does nothing. These read and write the
        // engine's live copy.

        private static Fix LiveGravity(BoplBody body)
        {
            IPhysicsCollider col = body.GetComponent<IPhysicsCollider>();
            if (col == null || !col.initHasBeenCalled) return body.gravityScale;
            PhysicsBody pb = col.GetBody();
            return pb.IsComposite() ? pb.compositeParent.combinedBody.gravityScale : pb.gravityScale;
        }

        public static void SetLiveGravity(BoplBody body, Fix gravity)
        {
            body.gravityScale = gravity; // for anything that copies it again later
            IPhysicsCollider col = body.GetComponent<IPhysicsCollider>();
            if (col == null || !col.initHasBeenCalled) return;

            DetPhysics det = DetPhysics.Get();
            int id = col.GetPhysicsParent().instanceId;
            if (col is DPhysicsCircle)
            {
                int i = det.circles.ColliderIndex(id);
                if (i < 0) return;
                if (det.circles.physicsBodies[i].IsComposite()) det.circles.physicsBodies[i].compositeParent.combinedBody.gravityScale = gravity;
                else det.circles.physicsBodies[i].gravityScale = gravity;
            }
            else if (col is DPhysicsBox)
            {
                int i = det.boxes.ColliderIndex(id);
                if (i < 0) return;
                if (det.boxes.physicsBodies[i].IsComposite()) det.boxes.physicsBodies[i].compositeParent.combinedBody.gravityScale = gravity;
                else det.boxes.physicsBodies[i].gravityScale = gravity;
            }
        }
    }
}
