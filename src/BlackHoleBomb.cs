using BoplFixedMath;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Replaces the explosion of our copied grenade. When the bomb goes off it spawns the
    /// game's real black hole (same swirling look, same pull on players, projectiles and
    /// objects, same interactions with other abilities), which then collapses after a few seconds.
    ///
    /// Everything here runs inside the game's synced simulation (UpdateSim / collision
    /// callbacks, Fix numbers only), so it plays out identically for every player online.
    /// </summary>
    [RequireComponent(typeof(Grenade))]
    public class BlackHoleBombDetonation : MonoUpdatable, IGrenadeDetonation, ICollisionCallback
    {
        /// <summary>The bomb goes off by itself this long after being thrown.</summary>
        public static readonly Fix FuseSeconds = (Fix)2.5f;

        private Grenade grenade;
        private Item item;
        private FixTransform fixTrans;
        private DPhysicsCircle hitbox;
        private bool detonated;

        public void Awake()
        {
            Updater.RegisterUpdatable(this);
            grenade = GetComponent<Grenade>();
            item = GetComponent<Item>();
            fixTrans = GetComponent<FixTransform>();
            hitbox = GetComponent<DPhysicsCircle>();
            if (hitbox != null) hitbox.RegisterCollisionCallback(this);
        }

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime) { }

        /// <summary>Goes off when it hits anything (wall, player, projectile...) once it has left the thrower's hand.</summary>
        public void OnCollide(CollisionInformation collision)
        {
            if (detonated || IsDestroyed || grenade == null) return;
            if (!grenade.hasBeenThrown || !grenade.DetonatesOnOwner) return;
            Detonate();
        }

        /// <summary>Called by the vanilla Grenade code when its fuse runs out, and by us on impact.</summary>
        public void Detonate()
        {
            if (detonated || IsDestroyed) return;
            detonated = true;

            GameObject prefab = AbilityRegistry.BlackHolePrefab;
            if (prefab != null)
            {
                int owner = item != null ? item.OwnerId : Constants.ENVIRONMENTAL_PLAYER_ID;
                GameObject holeObj = FixTransform.InstantiateFixed(prefab, fixTrans.position);
                holeObj.GetComponent<IPlayerIdHolder>()?.SetPlayerId(owner);

                BlackHole hole = holeObj.GetComponent<BlackHole>();
                if (hole != null)
                {
                    hole.OwnerId = owner;
                    holeObj.AddComponent<BlackHoleBombLifetime>().Setup(hole);
                }

                // A duplicated (cloned) bomb should not leave a permanent hole behind.
                if (fixTrans.IsDuplicated)
                {
                    DetPhysics.Get().AddObjectToDeleteList(holeObj.GetComponent<FixTransform>(), 1200);
                }

                if (grenade != null && grenade.thrower != null && !grenade.thrower.IsDestroyed && hole != null)
                {
                    // Lets the vanilla thrower clean up effects it spawned (same as smoke grenades do).
                    grenade.thrower.effectBuffer?.Add(hole);
                }
            }

            AudioManager.Get()?.Play("spawnBlackHole");
            Updater.DestroyFix(gameObject);
        }
    }

    /// <summary>
    /// Attached to the spawned black hole. Makes it pull harder on players (so they struggle
    /// to escape), then collapses it smoothly and removes it after a few seconds.
    /// </summary>
    public class BlackHoleBombLifetime : MonoUpdatable
    {
        /// <summary>How long the black hole lasts, in seconds (including the collapse).</summary>
        public static readonly Fix LifetimeSeconds = (Fix)5L;

        /// <summary>The last part of the lifetime, during which it shrinks away.</summary>
        public static readonly Fix CollapseSeconds = (Fix)0.75f;

        /// <summary>How much stronger than a normal black hole it pulls players.</summary>
        public static readonly Fix PlayerPullMultiplier = (Fix)2L;

        /// <summary>How big it starts compared to a fresh vanilla black hole.</summary>
        public static readonly Fix StartMassMultiplier = (Fix)2L;

        private BlackHole hole;
        private Fix lifetime = LifetimeSeconds;
        private Fix age;
        private Fix massAtCollapseStart;
        private Fix sizeAtCollapseStart;
        private bool collapsing;
        private bool finished;

        public void Setup(BlackHole blackHole)
        {
            hole = blackHole;
            hole.playerForce *= PlayerPullMultiplier;
            hole.SetMass(hole.GetMass() * StartMassMultiplier);
        }

        /// <summary>
        /// A temporary white hole (it pushes everything away instead of pulling), e.g. where two
        /// Invincible bopples bumped into each other. Made from the game's own black hole with
        /// its mass turned negative, which is how the game itself makes white holes.
        /// </summary>
        public static void SpawnWhiteHole(Vec2 at, Fix seconds)
        {
            GameObject prefab = AbilityRegistry.BlackHolePrefab;
            if (prefab == null) return;
            GameObject holeObj = FixTransform.InstantiateFixed(prefab, at);
            holeObj.GetComponent<IPlayerIdHolder>()?.SetPlayerId(Constants.ENVIRONMENTAL_PLAYER_ID);
            BlackHole hole = holeObj.GetComponent<BlackHole>();
            if (hole == null) return;
            hole.OwnerId = Constants.ENVIRONMENTAL_PLAYER_ID;
            var life = holeObj.AddComponent<BlackHoleBombLifetime>();
            life.hole = hole;
            life.lifetime = seconds;
            // A gentle one: normal strength, just pushing instead of pulling.
            hole.SetMass(-hole.GetMass());
            AudioManager.Get()?.Play("spawnBlackHole");
        }

        public void Awake()
        {
            Updater.RegisterUpdatable(this);
        }

        public override void Init() { }

        public override void UpdateSim(Fix simDeltaTime)
        {
            if (finished || hole == null || hole.IsDestroyed) return;

            age += simDeltaTime;

            if (!collapsing && age >= lifetime - CollapseSeconds)
            {
                collapsing = true;
                massAtCollapseStart = hole.GetMass();
                sizeAtCollapseStart = hole.targetSize;
                AudioManager.Get()?.Play("shrink");
            }

            if (collapsing)
            {
                Fix remaining = lifetime - age;
                // (A white hole's mass is below zero, so check for exactly zero.)
                if (remaining <= Fix.Zero || massAtCollapseStart == Fix.Zero)
                {
                    finished = true;
                    Updater.DestroyFix(hole.gameObject);
                    return;
                }
                // Shrink in step with the time left: full size and pull -> nothing.
                Fix left01 = remaining / CollapseSeconds;
                hole.SetMass(massAtCollapseStart * left01);
                // The hole normally never gets smaller than its starting size, so drive its
                // size directly while collapsing (it applies this on its next update).
                Fix size = sizeAtCollapseStart * left01;
                hole.prevTargetSize = size;
                hole.targetSize = size;
                hole.timeSinceLastGrowth = (Fix)100L;
            }
        }
    }
}
