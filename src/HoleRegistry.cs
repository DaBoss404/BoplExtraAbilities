using System.Collections.Generic;
using BoplFixedMath;
using HarmonyLib;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Every black hole and white hole in the round, in the order they appeared (the same on every
    /// computer), so the Gravity Gun can find the one its beam passes through.
    /// </summary>
    internal static class HoleRegistry
    {
        private static readonly List<BlackHole> holes = new List<BlackHole>();

        internal static void Add(BlackHole hole)
        {
            if (hole != null && !holes.Contains(hole)) holes.Add(hole);
        }

        internal static void Clear() => holes.Clear();

        /// <summary>The first hole the straight beam from pos touches within length, or null.</summary>
        internal static BlackHole ClosestOnBeam(Vec2 pos, Vec2 dir, Fix length, out Fix along)
        {
            along = length;
            BlackHole best = null;
            for (int i = holes.Count - 1; i >= 0; i--)
                if (holes[i] == null || holes[i].IsDestroyed) holes.RemoveAt(i);
            foreach (BlackHole h in holes)
            {
                if (h.dCircle == null || !h.gameObject.activeInHierarchy) continue;
                Vec2 toCentre = h.dCircle.position - pos;
                Fix t = Vec2.Dot(toCentre, dir);
                if (t < Fix.Zero || t > along) continue;
                Fix r = h.dCircle.radius + (Fix)0.3f;
                if (Vec2.SqrMagnitude(toCentre) - t * t > r * r) continue;
                along = t;
                best = h;
            }
            return best;
        }
    }

    [HarmonyPatch(typeof(BlackHole), nameof(BlackHole.Init))]
    internal static class BlackHole_Init_RegistryPatch
    {
        [HarmonyPostfix]
        private static void Postfix(BlackHole __instance) => HoleRegistry.Add(__instance);
    }

    [HarmonyPatch(typeof(Updater), nameof(Updater.PreLevelLoad))]
    internal static class Updater_PreLevelLoad_HolePatch
    {
        [HarmonyPostfix]
        private static void Postfix() => HoleRegistry.Clear();
    }
}
