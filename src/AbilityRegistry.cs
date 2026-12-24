using System.Collections.Generic;
using BepInEx.Configuration;
using BoplFixedMath;
using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Builds the two new ability prefabs and adds them to the game's ability lists,
    /// so they appear in the ability picker, in "Random", in mid-game ability select, etc.
    ///
    /// How the game identifies abilities (and why this works online):
    /// every ability is an entry (name + icon + prefab) in a NamedSpriteList. When a match
    /// starts online, each player's abilities are sent as the index of their NAME in that list.
    /// We always append our two entries at the end, in the same order, with fixed names,
    /// so every player running this mod ends up with an identical list.
    /// </summary>
    public static class AbilityRegistry
    {
        public const string BlackHoleBombName = "Black Hole Bomb";
        public const string GravityGunName = "Gravity Gun";
        public const string IncinerateName = "Incinerate";
        public const string InvincibleName = "Invincible";
        public const string FlameName = "Flame";
        public const string SpeedUpName = "Speed Up";
        public const string SlowDownName = "Slow Down";

        // Seconds between uses.
        public static readonly Fix BlackHoleBombCooldown = (Fix)8L;
        public static readonly Fix GravityGunCooldown = (Fix)6L;
        /// <summary>Incinerate's long charge-up.</summary>
        public static readonly Fix IncinerateCooldown = (Fix)22L;

        /// <summary>How long the Flame's jump-and-cast takes before the trail bursts.</summary>
        public static readonly Fix FlameCastSeconds = Fix.One;

        /// <summary>How long you hold Incinerate before the clap.</summary>
        public static readonly Fix IncinerateChargeSeconds = (Fix)5L;
        public static readonly Fix InvincibleCooldown = (Fix)12L;
        public static readonly Fix FlameCooldown = (Fix)12L;
        public static readonly Fix SpeedUpCooldown = (Fix)8L;
        public static readonly Fix SlowDownCooldown = (Fix)8L;

        private static bool built;
        private static bool failed;
        private static GameObject holder;
        // The abilities that were built successfully, in a fixed order.
        private static readonly List<NamedSprite> entries = new List<NamedSprite>();
        private static readonly HashSet<string> OurNames = new HashSet<string> { BlackHoleBombName, GravityGunName, IncinerateName, InvincibleName, FlameName, SpeedUpName, SlowDownName };

        /// <summary>Prefab of the game's real black hole (taken from the vanilla Black Hole ability).</summary>
        internal static GameObject BlackHolePrefab;

        /// <summary>The game's Black Hole ability (Incinerate borrows its clap animation).</summary>
        internal static BlackHoleClap BlackHoleClapper;

        /// <summary>Icon textures we created, so the cooldown indicator can treat them specially.</summary>
        internal static readonly HashSet<Texture> OurTextures = new HashSet<Texture>();

        /// <summary>Whether the 7 new abilities are added to the game (read once at startup).</summary>
        internal static ConfigEntry<bool> AbilitiesSetting;
        private static bool? abilitiesOn;
        internal static bool AbilitiesOn
        {
            get
            {
                if (abilitiesOn == null) abilitiesOn = AbilitiesSetting == null || AbilitiesSetting.Value;
                return abilitiesOn.Value;
            }
        }

        /// <summary>
        /// Adds our abilities to <paramref name="list"/> if it is a full ability list and they are not in it yet.
        /// Safe to call many times on the same list.
        /// </summary>
        public static void EnsureRegistered(NamedSpriteList list, string from = "?")
        {
            if (list == null || list.sprites == null || failed) return;
            if (!AbilitiesOn)
            {
                LogOnce("off", "Modded abilities are switched off: the ability list stays like normal Bopl Battle.");
                return;
            }
            if (!built) Build(list, from);
            if (!built) return;

            // Only touch lists that contain the vanilla Grenade ability (i.e. real ability lists),
            // and never add twice.
            bool hasGrenade = false, hasOurs = false;
            foreach (NamedSprite s in list.sprites)
            {
                if (s.associatedGameObject != null && s.associatedGameObject == blackHoleBombBase) hasGrenade = true;
                if (OurNames.Contains(s.name)) hasOurs = true;
            }
            if (hasOurs) return;
            if (!hasGrenade)
            {
                LogOnce("skip:" + list.GetInstanceID(), $"Not adding to list '{list.name}' ({list.sprites.Count} entries, from {from}): it has no Grenade ability, so it isn't the main ability list.");
                return;
            }

            // Always the same order, so every player's list matches online.
            list.sprites.AddRange(entries);
            Plugin.Log.LogInfo($"Added {entries.Count} new abilities to ability list '{list.name}' (from {from}, now {list.sprites.Count} entries).");
        }

        private static readonly HashSet<string> logged = new HashSet<string>();
        internal static void LogOnce(string key, string message)
        {
            if (logged.Add(key)) Plugin.Log.LogInfo(message);
        }

        private static GameObject blackHoleBombBase;

        private static void Build(NamedSpriteList list, string from)
        {
            // 1. Find the vanilla abilities we build on, by what they contain (not by name,
            //    so this keeps working if the game renames them).
            NamedSprite grenadeEntry = default;
            int grenadeScore = 0;
            foreach (NamedSprite s in list.sprites)
            {
                GameObject go = s.associatedGameObject;
                if (go == null) continue;

                ThrowItem2 thrower = go.GetComponent<ThrowItem2>();
                if (thrower != null && thrower.ItemPrefab != null && thrower.ItemPrefab.GetComponent<Grenade>() != null)
                {
                    // Prefer the plain explosive grenade over other throwables (smoke etc.).
                    int score = 1;
                    if (thrower.ItemPrefab.GetComponent<GrenadeExplode>() != null) score += 2;
                    if (thrower.isExplosiveGrenade) score += 1;
                    if (s.name != null && s.name.ToLowerInvariant().Contains("grenade")) score += 1;
                    if (score > grenadeScore) { grenadeScore = score; grenadeEntry = s; }
                }

                if (BlackHoleClapper == null && go.GetComponent<BlackHoleClap>() != null)
                {
                    BlackHoleClapper = go.GetComponent<BlackHoleClap>();
                    if (BlackHolePrefab == null && BlackHoleClapper.blackHolePrefab != null) BlackHolePrefab = BlackHoleClapper.blackHolePrefab.gameObject;
                }
                if (BlackHolePrefab == null)
                {
                    CastSpell spell = go.GetComponent<CastSpell>();
                    if (spell != null && spell.spell != null && spell.spell.GetComponent<BlackHole>() != null)
                    {
                        BlackHolePrefab = spell.spell;
                    }
                }
            }

            if (BlackHolePrefab == null)
            {
                // Backup: any black hole template the game has loaded (not one sitting in a level).
                foreach (BlackHole bh in Resources.FindObjectsOfTypeAll<BlackHole>())
                {
                    if (bh != null && !bh.gameObject.scene.IsValid()) { BlackHolePrefab = bh.gameObject; break; }
                }
            }

            if (grenadeScore == 0 || BlackHolePrefab == null)
            {
                var names = new List<string>();
                foreach (NamedSprite s in list.sprites) names.Add(s.name);
                LogOnce("nobase:" + list.GetInstanceID(),
                    $"List '{list.name}' (from {from}, {list.sprites.Count} entries) - grenade found: {grenadeScore > 0}, black hole found: {BlackHolePrefab != null}. " +
                    $"Entries: {string.Join(", ", names.ToArray())}");
                return;
            }

            try
            {
                // Inactive, never-unloaded container. Objects inside it never run (no Awake),
                // so our templates don't take part in the simulation. Copies the game makes
                // from them are created outside it and run normally.
                holder = new GameObject("BoplExtraAbilities_Prefabs");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);

                blackHoleBombBase = grenadeEntry.associatedGameObject;
                // Each ability is built on its own: if one fails, the others still work.
                TryBuild(BlackHoleBombName, () => BuildBlackHoleBomb(grenadeEntry));
                TryBuild(GravityGunName, () => BuildBeamGun(list, GravityGunName, IconPainter.Kind.GravityGun, BeamKind.Gravity, GravityGunCooldown, grenadeEntry.sprite));
                TryBuild(IncinerateName, () => BuildIncinerate(list, grenadeEntry.sprite));
                TryBuild(InvincibleName, () => BuildEffect(list, InvincibleName, IconPainter.Kind.Invincible, PlayerEffects.Kind.Invincible, InvincibleCooldown, grenadeEntry.sprite));
                TryBuild(FlameName, () => BuildFlame(list, grenadeEntry.sprite));
                TryBuild(SpeedUpName, () => BuildBeamGun(list, SpeedUpName, IconPainter.Kind.SpeedUp, BeamKind.SpeedUp, SpeedUpCooldown, grenadeEntry.sprite));
                TryBuild(SlowDownName, () => BuildBeamGun(list, SlowDownName, IconPainter.Kind.SlowDown, BeamKind.SlowDown, SlowDownCooldown, grenadeEntry.sprite));
                built = true;
                Plugin.Log.LogInfo($"Built abilities (from {from}; based on '{grenadeEntry.name}', black hole from '{BlackHolePrefab.name}').");
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.Log.LogError("Could not build the new abilities, they will be disabled: " + e);
            }
        }

        private static void TryBuild(string name, System.Func<NamedSprite> build)
        {
            try
            {
                entries.Add(build());
                Plugin.Log.LogInfo($"Built '{name}'.");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"Could not build '{name}', it will be left out: {e}");
            }
        }

        private static NamedSprite BuildBlackHoleBomb(NamedSprite grenadeEntry)
        {
            // Copy of the vanilla grenade throw ability (aiming, throwing, cooldown all reused).
            GameObject ability = Object.Instantiate(grenadeEntry.associatedGameObject, holder.transform);
            ability.name = BlackHoleBombName; // must equal the list entry name (used for online sync)
            SetCooldown(ability, BlackHoleBombCooldown);

            ThrowItem2 thrower = ability.GetComponent<ThrowItem2>();

            // Copy of the vanilla grenade object, with its explosion swapped for ours.
            BoplBody bomb = Object.Instantiate(thrower.ItemPrefab, holder.transform);
            bomb.name = "BlackHoleBombProjectile";
            foreach (IGrenadeDetonation old in bomb.GetComponents<IGrenadeDetonation>())
            {
                Object.DestroyImmediate((Component)old);
            }
            bomb.gameObject.AddComponent<BlackHoleBombDetonation>();

            // Make sure it always goes off by itself if it doesn't hit anything.
            Grenade grenade = bomb.GetComponent<Grenade>();
            grenade.timedExplosion = true;
            grenade.detonationTime = BlackHoleBombDetonation.FuseSeconds;

            // Swap the green grenade picture for our purple bomb, both on the thrown bomb and on
            // the "held in hand" copy the thrower shows while aiming (so it never flashes green).
            Sprite grenadeSprite = MainSprite(bomb.gameObject);
            if (grenadeSprite != null)
            {
                Sprite bombSprite = IconPainter.PaintBomb(grenadeSprite);
                int swapped = ReplaceSprite(bomb.gameObject, grenadeSprite, bombSprite)
                            + ReplaceSprite(ability, grenadeSprite, bombSprite);
                Plugin.Log.LogInfo($"Replaced the grenade picture in {swapped} place(s).");
            }

            thrower.ItemPrefab = bomb;
            thrower.isExplosiveGrenade = false;

            Sprite icon = IconPainter.PaintIcon(IconPainter.Kind.BlackHoleBomb, grenadeEntry.sprite);
            OurTextures.Add(icon.texture);
            return new NamedSprite(BlackHoleBombName, icon, ability, true);
        }

        /// <summary>
        /// A copy of one of the game's aimable ray guns (you turn into the gun, aim, and let go to
        /// fire), with its shot swapped for one of our beams.
        /// </summary>
        private static NamedSprite BuildBeamGun(NamedSpriteList list, string name, IconPainter.Kind iconKind,
                                                BeamKind kind, Fix cooldown, Sprite iconSizeReference)
        {
            Sprite icon = IconPainter.PaintIcon(iconKind, iconSizeReference);
            OurTextures.Add(icon.texture);

            GameObject baseGun = FindGunBase(list, out string baseName);
            if (baseGun == null) throw new System.Exception("No aimable gun ability found to build the " + name + " from.");

            // Remember what the game's ray can hit, so our beams hit the same things
            // (players in every form they can be in).
            if (GravityGunCaster.VanillaMask == 0)
            {
                foreach (ShootQuantum q in Resources.FindObjectsOfTypeAll<ShootQuantum>())
                {
                    int m = q.collisionMask.value, keep = 0;
                    for (int layer = 0; layer < 32; layer++)
                    {
                        if ((m & (1 << layer)) == 0) continue;
                        string ln = LayerMask.LayerToName(layer).ToLowerInvariant();
                        if (ln.Contains("player") || ln.Contains("hurt") || ln.Contains("ability")) keep |= 1 << layer;
                    }
                    GravityGunCaster.VanillaMask = keep;
                    LogOnce("beammask", $"Beam can hit layers: {keep} (from the game's ray gun's {m}).");
                    break;
                }
            }

            GameObject gun = Object.Instantiate(baseGun, holder.transform);
            gun.name = name; // must equal the list entry name (used for online sync)
            SetCooldown(gun, cooldown);
            foreach (IGun old in gun.GetComponents<IGun>())
            {
                Object.DestroyImmediate((Component)old);
            }
            gun.AddComponent<GravityGunShooter>().kind = kind;
            Plugin.Log.LogInfo($"{name} is based on the '{baseName}' gun.");
            return new NamedSprite(name, icon, gun, true);
        }

        /// <summary>The game's Time Stop ability (the base for Incinerate and the Flame).</summary>
        private static GameObject FindTimeStop(NamedSpriteList list, out string baseName)
        {
            foreach (NamedSprite s in list.sprites)
            {
                CastSpell cs = s.associatedGameObject != null ? s.associatedGameObject.GetComponent<CastSpell>() : null;
                if (cs != null && cs.spell != null && cs.spell.GetComponent<TimeStop>() != null)
                {
                    baseName = s.name;
                    return s.associatedGameObject;
                }
            }
            baseName = null;
            return null;
        }

        private static NamedSprite BuildFlame(NamedSpriteList list, Sprite iconSizeReference)
        {
            Sprite icon = IconPainter.PaintIcon(IconPainter.Kind.Flame, iconSizeReference);
            OurTextures.Add(icon.texture);

            // A copy of Time Stop: you jump up and do its casting animation (without its dark and
            // orange glow), and what it casts is the burst that sets your slime trail alight.
            GameObject baseSpell = FindTimeStop(list, out string baseName);
            if (baseSpell == null) throw new System.Exception("The Time Stop ability wasn't found, so the Flame can't be built.");

            GameObject burstPrefab = new GameObject("FlameBurst");
            burstPrefab.transform.SetParent(holder.transform, false);
            burstPrefab.AddComponent<FixTransform>();
            burstPrefab.AddComponent<FlameBurstSpell>();

            GameObject flame = Object.Instantiate(baseSpell, holder.transform);
            flame.name = FlameName; // must equal the list entry name (used for online sync)
            SetCooldown(flame, FlameCooldown);
            CastSpell spell = flame.GetComponent<CastSpell>();
            spell.spell = burstPrefab;
            spell.onlyCastableOnce = false;
            spell.castTime = FlameCastSeconds;
            spell.affectMusicVolume = false;
            spell.soundEffectOnCast = "meteor_jump";
            spell.cameraShake = AnimationCurve.Linear(0f, 0f, 1f, 0.25f);

            // Hide Time Stop's glow (keep the objects: the game still talks to them).
            DarknessAura aura = spell.Aura;
            if (aura != null)
            {
                foreach (SpriteRenderer r in new[] { aura.redGlow, aura.blackGlow, aura.blackStreams, aura.BlackFade, aura.OrangeFlare })
                    if (r != null) r.enabled = false;
                aura.TargetColor = Color.white;
            }
            flame.AddComponent<FlameCastLook>();
            flame.AddComponent<QuietAuraExit>();
            Plugin.Log.LogInfo($"Flame is based on '{baseName}'.");
            return new NamedSprite(FlameName, icon, flame, true);
        }

        private static NamedSprite BuildIncinerate(NamedSpriteList list, Sprite iconSizeReference)
        {
            Sprite icon = IconPainter.PaintIcon(IconPainter.Kind.Incinerate, iconSizeReference);
            OurTextures.Add(icon.texture);

            // A copy of the game's Time Stop ability (you transform and channel, with its purple
            // and orange glow), but you spin, and what it casts at the end is the kill.
            GameObject baseSpell = FindTimeStop(list, out string baseName);
            if (baseSpell == null) throw new System.Exception("The Time Stop ability wasn't found, so Incinerate can't be built.");

            GameObject killPrefab = new GameObject("IncinerateSpell");
            killPrefab.transform.SetParent(holder.transform, false);
            killPrefab.AddComponent<FixTransform>();
            killPrefab.AddComponent<IncinerateSpell>();

            GameObject incinerate = Object.Instantiate(baseSpell, holder.transform);
            incinerate.name = IncinerateName; // must equal the list entry name (used for online sync)
            SetCooldown(incinerate, IncinerateCooldown);
            CastSpell spell = incinerate.GetComponent<CastSpell>();
            spell.spell = killPrefab;
            spell.onlyCastableOnce = false;
            spell.soundEffectOnCast = "lightning";
            spell.castTime = IncinerateChargeSeconds;

            // End with the Black Hole ability's clap (its "clap in the air" animation) instead of
            // Time Stop's cast. No black hole: only the animation is borrowed.
            try
            {
                AnimationData clap = BlackHoleClapper != null ? BlackHoleClapper.animData : null;
                AnimationData own = spell.animData;
                if (clap != null && own != null && clap.spriteFrames.ContainsKey("enterAir") && clap.spriteFrames.ContainsKey("exitAir"))
                {
                    AnimationData mixed = ScriptableObject.CreateInstance<AnimationData>();
                    mixed.name = "IncinerateAnimations";
                    mixed.defaultFrameDuration = own.defaultFrameDuration;
                    mixed.spriteFrames = new Dictionary<string, SpriteFrame[]>(own.spriteFrames);
                    mixed.velocityFrames = new Dictionary<string, VelocityFrame[]>(own.velocityFrames);
                    mixed.animation2DFrames = new Dictionary<string, Animation2DFrame[]>(own.animation2DFrames);
                    mixed.spriteFrames["castSpell"] = clap.GetAnimation("enterAir");       // the clap
                    mixed.spriteFrames["easeOutSpellCast"] = clap.GetAnimation("exitAir"); // and back
                    Object.DontDestroyOnLoad(mixed);
                    spell.animData = mixed;
                    Plugin.Log.LogInfo("Incinerate ends with the Black Hole ability's clap.");
                }
                else Plugin.Log.LogInfo("Black Hole clap animation not found: Incinerate keeps Time Stop's animation.");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("Couldn't borrow the Black Hole clap for Incinerate: " + e.Message);
            }

            incinerate.AddComponent<QuietAuraExit>(); // no black bubble left behind at the end
            Plugin.Log.LogInfo($"Incinerate is based on '{baseName}'.");
            return new NamedSprite(IncinerateName, icon, incinerate, true);
        }

        /// <summary>
        /// A press-and-go ability: a copy of the game's Teleport with the teleporting taken out,
        /// which starts one of our effects instead.
        /// </summary>
        private static NamedSprite BuildEffect(NamedSpriteList list, string name, IconPainter.Kind iconKind,
                                               PlayerEffects.Kind effect, Fix cooldown, Sprite iconSizeReference)
        {
            Sprite icon = IconPainter.PaintIcon(iconKind, iconSizeReference);
            OurTextures.Add(icon.texture);

            GameObject baseInstant = null;
            foreach (NamedSprite s in list.sprites)
            {
                GameObject go = s.associatedGameObject;
                if (go == null || go.GetComponent<InstantAbility>() == null) continue;
                if (go.GetComponent<Teleport>() != null) { baseInstant = go; break; }
                if (baseInstant == null && !go.GetComponent<InstantAbility>().isHookshot) baseInstant = go;
            }

            GameObject ability;
            InstantAbility instant;
            if (baseInstant != null)
            {
                ability = Object.Instantiate(baseInstant, holder.transform);
                instant = ability.GetComponent<InstantAbility>();
                // Take out what the original did when used.
                foreach (MonoBehaviour mb in ability.GetComponents<MonoBehaviour>())
                {
                    if (mb is InstantAbility || mb is FixTransform) continue;
                    Object.DestroyImmediate(mb);
                }
                if (instant.funcOnEnter != null)
                {
                    for (int i = 0; i < instant.funcOnEnter.GetPersistentEventCount(); i++)
                        instant.funcOnEnter.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
                }
                instant.EffectOnEnter = null;
                instant.AudioOnCast = null;
            }
            else
            {
                ability = new GameObject(name);
                ability.transform.SetParent(holder.transform, false);
                ability.AddComponent<FixTransform>();
                instant = ability.AddComponent<InstantAbility>();
            }
            ability.name = name; // must equal the list entry name (used for online sync)
            instant.SetCoolDown(cooldown);
            ability.AddComponent<EffectCaster>().kind = effect;
            return new NamedSprite(name, icon, ability, true);
        }

        /// <summary>Finds a vanilla "transform into a gun" ability, preferring the single-ray blink gun.</summary>
        private static GameObject FindGunBase(NamedSpriteList list, out string name)
        {
            GameObject best = null;
            name = null;
            int bestScore = 0;
            foreach (NamedSprite s in list.sprites)
            {
                GameObject go = s.associatedGameObject;
                if (go == null || go.GetComponent<GunTransform>() == null) continue;
                IGun gun = go.GetComponent<IGun>();
                if (gun == null) continue;

                int score = 1;
                if (gun is ShootQuantum) score = 3;          // one straight ray, bounces off water
                else if (gun is ShootScaleChange) score = 2;
                if (score > bestScore) { bestScore = score; best = go; name = s.name; }
            }
            return best;
        }

        /// <summary>The picture an object shows: its own renderer if it has one, else the first one found.</summary>
        private static Sprite MainSprite(GameObject go)
        {
            SpriteRenderer own = go.GetComponent<SpriteRenderer>();
            if (own != null && own.sprite != null) return own.sprite;
            foreach (SpriteRenderer r in go.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.sprite != null) return r.sprite;
            return null;
        }

        private static int ReplaceSprite(GameObject root, Sprite from, Sprite to)
        {
            int n = 0;
            foreach (SpriteRenderer r in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (r.sprite == from || (r.sprite != null && from != null && r.sprite.texture == from.texture && r.sprite.rect == from.rect))
                {
                    r.sprite = to;
                    r.color = Color.white;
                    n++;
                }
            }
            return n;
        }

        private static void SetCooldown(GameObject ability, Fix cooldown)
        {
            Ability a = ability.GetComponent<Ability>();
            if (a != null) a.Cooldown = cooldown;
        }
    }

    // ---------------------------------------------------------------------------------
    // Hooks: every game object that owns an ability list gets our abilities added
    // before it uses the list. (Most of them share one list; adding is idempotent.)
    // ---------------------------------------------------------------------------------

    public static class ListHookHelper
    {
        public static void AddToAllListsOn(object instance)
        {
            if (instance == null) return;
            string from = instance.GetType().Name;
            AbilityRegistry.LogOnce("hook:" + from, $"Checking ability lists on {from}.");
            try
            {
                foreach (var field in AccessTools.GetDeclaredFields(instance.GetType()))
                {
                    if (field.FieldType == typeof(NamedSpriteList))
                    {
                        AbilityRegistry.EnsureRegistered(field.GetValue(instance) as NamedSpriteList, from + "." + field.Name);
                    }
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"Error while adding abilities (from {from}): {e}");
            }
        }

        /// <summary>For when the game set up its lists before this mod loaded.</summary>
        public static void TryNow()
        {
            if (SteamManager.instance != null) AddToAllListsOn(SteamManager.instance);
            else AbilityRegistry.LogOnce("nosteam", "Game not set up yet; will add abilities when the ability menus open.");
        }
    }

    [HarmonyPatch(typeof(SteamManager), "Awake")]
    internal static class SteamManager_Awake_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(SteamManager __instance) => ListHookHelper.AddToAllListsOn(__instance);
    }

    [HarmonyPatch]
    internal static class ListOwners_Awake_Patch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            System.Type[] owners =
            {
                typeof(AbilityGrid), typeof(SelectAbility), typeof(MidGameAbilitySelect),
                typeof(RandomAbility), typeof(DynamicAbilityPickup), typeof(SlimeController),
                typeof(AchievementHandler), typeof(CharacterSelectHandler), typeof(CharacterSelectHandler_online),
            };
            foreach (System.Type t in owners)
            {
                var m = AccessTools.DeclaredMethod(t, "Awake");
                if (m != null) yield return m;
            }
        }

        // Prefix: the ability grid builds its buttons inside Awake, so we must add first.
        [HarmonyPrefix]
        private static void Prefix(object __instance) => ListHookHelper.AddToAllListsOn(__instance);
    }
}
