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

            // Start a little outside the shooter so the beam doesn't hit them.
            Fix startOffset = (Fix)2L * shooter.Scale;
            Vec2 start = origin + dir * startOffset;

            int mask = LayerMask.GetMask("wall", "Player", "Ability");
            RaycastInformation hit = DetPhysics.Get().RaycastToClosest(start, dir, Range, mask);

            Vec2 end = start + dir * Range;
            int victimId = -1;
            PlayerPhysics victimPhysics = null;

            if (hit.HitSomething())
            {
                end = hit.nearPos;
                FixTransform hitTrans = hit.pp.fixTrans;
                if (hitTrans != null && hit.layer != LayerMask.NameToLayer("wall"))
                {
                    int id = GravityReversal.OwnerOf(hitTrans);
                    if (id >= 0 && id != shooterId)
                    {
                        victimId = id;
                        victimPhysics = hitTrans.GetComponent<PlayerPhysics>();
                    }
                }
            }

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
            GravityBeamVisual.Spawn(start, end, victimId >= 0);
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

        public static void Spawn(Vec2 start, Vec2 end, bool hitPlayer)
        {
            GameObject go = new GameObject("GravityBeam");
            GravityBeamVisual v = go.AddComponent<GravityBeamVisual>();
            v.Setup(new Vector3((float)start.x, (float)start.y, 0f), new Vector3((float)end.x, (float)end.y, 0f), hitPlayer);
        }

        private void Setup(Vector3 from, Vector3 to, bool hit)
        {
            hitPlayer = hit;
            end = to;
            glow = MakeLine(1.1f, new Color(0.6f, 0.25f, 1f, 0.35f), 40);
            core = MakeLine(0.35f, new Color(0.95f, 0.85f, 1f, 1f), 41);
            glow.SetPositions(new[] { from, to });
            core.SetPositions(new[] { from, to });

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
