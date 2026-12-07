using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// The Slingshot. Built on the game's own "transform and aim" ability (the one its ray guns use):
    /// - Hold the ability button: you turn into a slingshot. If you're in the air you drop and
    ///   stick to the platform you land on.
    /// - Aim, then let go: you're launched in the aim direction.
    ///
    /// The launch happens inside the game's synced simulation, so it's the same for everyone online.
    /// </summary>
    public class SlingshotShooter : MonoBehaviour, IGun
    {
        /// <summary>Launch speed from your own movement (a normal jump is 30).</summary>
        public static readonly Fix LaunchSpeed = (Fix)42L;

        /// <summary>Extra push on top, like being knocked by an explosion (fades over time).</summary>
        public static readonly Fix LaunchPush = (Fix)18L;

        // Called by the game when the slingshot is released. The launch itself is applied right
        // after, in GunTransform_Fire_Patch, because the game sets your speed after calling this.
        public void Shoot(Vec2 firepoint, Vec2 direction, ref bool hasFired, int playerId, bool alreadyHitWater)
        {
            hasFired = true;
            AudioManager.Get()?.Play("arrowShoot");
        }
    }

    [HarmonyPatch(typeof(GunTransform), "Fire")]
    internal static class GunTransform_Fire_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(GunTransform __instance, Vec2 inputVector)
        {
            if (__instance.GetComponent<SlingshotShooter>() == null) return;

            Vec2 dir = Vec2.NormalizedSafe(inputVector);
            if (Vec2.SqrMagnitude(dir) < (Fix)0.01f) dir = Vec2.up;

            PlayerPhysics physics = __instance.physics;
            PlayerBody body = __instance.body;
            if (physics == null || body == null) return;

            physics.gravity_modifier = Fix.One;
            if (physics.IsGrounded()) physics.UnGround(true, false);
            body.selfImposedVelocity = dir * SlingshotShooter.LaunchSpeed;
            body.externalVelocity = dir * SlingshotShooter.LaunchPush;
        }
    }

    /// <summary>While aiming, fall normally (instead of hovering like the guns) so you land and stick to a platform.</summary>
    [HarmonyPatch(typeof(GunTransform), nameof(GunTransform.UpdateSim))]
    internal static class GunTransform_UpdateSim_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(GunTransform __instance)
        {
            if (__instance.hasFired || __instance.physics == null) return;
            if (__instance.GetComponent<SlingshotShooter>() == null) return;
            if (!__instance.physics.IsGrounded()) __instance.physics.gravity_modifier = Fix.One;
        }
    }

    /// <summary>
    /// Draws the slingshot instead of the gun, with your own slime (in your colour) loaded in
    /// its pouch. Visual only.
    /// </summary>
    public class SlingshotVisual : MonoBehaviour
    {
        internal static Sprite SlingshotSprite;

        private SpriteRenderer main;
        private SpriteRenderer frame;
        private SpriteRenderer slime;
        private Ability ability;
        private GunTransform gun;

        private void Awake()
        {
            main = GetComponent<SpriteRenderer>();
            ability = GetComponent<Ability>();
            gun = GetComponent<GunTransform>();

            frame = MakeChild("SlingshotFrame");
            frame.sprite = SlingshotSprite;
            slime = MakeChild("SlingshotSlime");
            float halfWidth = SlingshotSprite != null ? SlingshotSprite.bounds.extents.x : 1f;
            slime.transform.localPosition = new Vector3(halfWidth * IconPainter.SlingshotPouch, 0f, 0f);
        }

        private SpriteRenderer MakeChild(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.AddComponent<SpriteRenderer>();
        }

        private void LateUpdate()
        {
            if (main == null) return;
            main.enabled = false; // hide the gun picture; we draw the slingshot instead

            frame.sortingLayerID = slime.sortingLayerID = main.sortingLayerID;
            frame.sortingOrder = main.sortingOrder;
            slime.sortingOrder = main.sortingOrder + 1;

            bool fired = gun != null && gun.hasFired;
            slime.enabled = !fired; // the slime has left the pouch

            if (!fired && ability != null)
            {
                PlayerInfo info = ability.GetPlayerInfo();
                SlimeController sc = info.slimeController;
                SpriteRenderer slimeRen = sc != null ? sc.GetPlayerSprite() : null;
                if (slimeRen != null)
                {
                    slime.sprite = slimeRen.sprite;
                    // Size the slime to fit the pouch.
                    float frameWidth = SlingshotSprite != null ? SlingshotSprite.bounds.size.x : 2f;
                    float slimeWidth = slimeRen.sprite != null ? slimeRen.sprite.bounds.size.x : 0f;
                    if (slimeWidth > 0.001f) slime.transform.localScale = Vector3.one * (frameWidth * 0.32f / slimeWidth);
                    slime.sharedMaterial = info.playerMaterial != null ? info.playerMaterial : slimeRen.sharedMaterial;
                }
            }
        }
    }
}
