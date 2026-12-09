using HarmonyLib;
using UnityEngine;

namespace BoplExtraAbilities
{
    /// <summary>
    /// The coloured circle behind our ability icons during a match.
    ///
    /// The game draws that circle with a special effect that only lines up with its own icon
    /// sheet, which squashed it on ours. So for our icons that effect is switched off, and we
    /// draw a full, round circle in the team's colour behind the icon instead. Visual only.
    /// </summary>
    public class IconBackground : MonoBehaviour
    {
        /// <summary>Circle size compared to the icon's picture.</summary>
        public const float CircleSize = 0.66f;

        private static readonly Vector4 GameCircle = IconPainter.TeamCircle;
        private static Sprite disc, ring;

        /// <summary>The dark blue outline around the circle, like the game's own icons.</summary>
        private static readonly Color Outline = new Color(0.05f, 0.14f, 0.30f);

        private AbilityReadyIndicator indicator;
        private SpriteRenderer icon;
        private SpriteRenderer circle;
        private SpriteRenderer outline;
        private Color teamColour = new Color(0.3f, 0.6f, 1f);
        private bool ours;

        internal static IconBackground For(AbilityReadyIndicator ind)
        {
            IconBackground bg = ind.GetComponent<IconBackground>();
            if (bg == null)
            {
                bg = ind.gameObject.AddComponent<IconBackground>();
                bg.indicator = ind;
            }
            return bg;
        }

        internal void SetTeamColour(Color c) => teamColour = c;

        internal void OnSprite(Sprite sprite)
        {
            icon = indicator.GetSpriteRen();
            if (icon == null) return;
            ours = sprite != null && AbilityRegistry.OurTextures.Contains(sprite.texture);

            // Our icons: switch the game's circle off. Others: make sure it's on.
            icon.material.SetVector("_CircleExtents", ours ? Vector4.zero : GameCircle);

            if (ours)
            {
                if (disc == null) disc = IconPainter.PaintDisc(100f);
                if (ring == null) ring = IconPainter.PaintRing(100f, 0.10f);
                if (circle == null)
                {
                    var go = new GameObject("TeamCircle");
                    go.transform.SetParent(transform, false);
                    circle = go.AddComponent<SpriteRenderer>();
                    circle.sprite = disc;
                    var o = new GameObject("Outline");
                    o.transform.SetParent(go.transform, false);
                    outline = o.AddComponent<SpriteRenderer>();
                    outline.sprite = ring;
                    outline.color = Outline;
                }
                // Size: a fraction of the icon picture's width (disc is 2.56 units wide at 100 px per unit).
                float iconWidth = sprite.rect.width / sprite.pixelsPerUnit;
                float s = iconWidth * CircleSize / (disc.rect.width / disc.pixelsPerUnit);
                // Centre it on the icon picture.
                Vector2 centre = (sprite.rect.size * 0.5f - sprite.pivot) / sprite.pixelsPerUnit;
                circle.transform.localPosition = new Vector3(centre.x, centre.y, 0f);
                circle.transform.localScale = new Vector3(s, s, 1f);
            }
            if (circle != null) circle.enabled = outline.enabled = ours;
        }

        private void LateUpdate()
        {
            if (circle == null || icon == null) return;
            circle.enabled = outline.enabled = ours && icon.enabled && icon.gameObject.activeInHierarchy;
            if (!circle.enabled) return;
            circle.sortingLayerID = outline.sortingLayerID = icon.sortingLayerID;
            circle.sortingOrder = icon.sortingOrder - 2;
            outline.sortingOrder = icon.sortingOrder - 1;
            Color oc = Outline;
            oc.a = icon.color.a;
            outline.color = oc;

            // Dimmer while the ability is charging, full colour when it's ready.
            float done = 1f;
            try { done = icon.material.GetFloat("_PercentDone"); } catch { }
            Color c = Color.Lerp(teamColour * 0.55f, teamColour, done >= 0.999f ? 1f : 0f);
            c.a = icon.color.a;
            circle.color = c;
        }
    }

    [HarmonyPatch(typeof(AbilityReadyIndicator), nameof(AbilityReadyIndicator.SetSprite))]
    internal static class AbilityReadyIndicator_SetSprite_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(AbilityReadyIndicator __instance, Sprite sprite)
        {
            try { IconBackground.For(__instance).OnSprite(__instance.GetSpriteRen()?.sprite ?? sprite); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("iconbg", "Icon background error: " + e); }
        }
    }

    [HarmonyPatch(typeof(AbilityReadyIndicator), nameof(AbilityReadyIndicator.SetColor))]
    internal static class AbilityReadyIndicator_SetColor_Patch
    {
        [HarmonyPostfix]
        private static void Postfix(AbilityReadyIndicator __instance, Color c)
        {
            try { IconBackground.For(__instance).SetTeamColour(c); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("iconbgc", "Icon background error: " + e); }
        }
    }
}
