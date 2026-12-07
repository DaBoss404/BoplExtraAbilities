using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Makes the ability picker scrollable when there are more abilities than fit in the panel.
    ///
    /// - It scrolls by itself to keep the selected ability visible (keyboard and controller).
    /// - The mouse wheel scrolls it too.
    /// - A scroll bar on the right shows where you are; you can grab and drag it with the mouse,
    ///   or click the bar to jump there.
    /// - Icons that are scrolled out of the panel are hidden, so nothing sticks out of it.
    ///
    /// The game lays out the picker once, when it opens. This only shifts those icons up and
    /// down afterwards, and moves the selection circle with them. It's purely menu visuals,
    /// so it has no effect on matches or online play.
    /// </summary>
    public class AbilityGridScroller : MonoBehaviour
    {
        private AbilityGrid grid;
        private float[] baseY;
        private float maxScroll;     // how far up the icons can move (UI units)
        private float scroll;        // current offset
        private float targetScroll;
        private int lastSelected = -1;

        private float viewTop, viewBottom;

        private RectTransform track;
        private RectTransform thumb;
        private Camera uiCamera;
        private bool dragging;
        private float dragGrabOffset; // where on the thumb it was grabbed

        public static void Attach(AbilityGrid grid)
        {
            if (grid == null || grid.grid == null || grid.grid.Length == 0) return;
            if (grid.GetComponent<AbilityGridScroller>() != null) return;
            grid.gameObject.AddComponent<AbilityGridScroller>().Setup(grid);
        }

        private void Setup(AbilityGrid g)
        {
            grid = g;
            baseY = new float[grid.grid.Length];
            float lowest = float.MaxValue;
            for (int i = 0; i < baseY.Length; i++)
            {
                baseY[i] = grid.grid[i].rectTrans.anchoredPosition.y;
                lowest = Mathf.Min(lowest, baseY[i]);
            }

            Rect r = grid.recTrans.rect;
            float half = grid.entrySize * 0.5f;
            // The visible area: from the first row down to the bottom of the panel.
            viewTop = baseY[0] + half;
            viewBottom = -r.height / 2f + half * 0.2f;
            maxScroll = Mathf.Max(0f, (viewBottom + half) - lowest);

            if (maxScroll <= 0.5f)
            {
                enabled = false; // everything fits: nothing to do
                return;
            }

            BuildScrollBar(r);
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) uiCamera = canvas.worldCamera;
            Plugin.Log.LogInfo($"Ability picker: {grid.grid.Length} abilities, made scrollable.");
        }

        private void BuildScrollBar(Rect r)
        {
            float half = grid.entrySize * 0.5f;
            float height = viewTop - viewBottom;
            float width = Mathf.Max(10f, grid.entrySize * 0.22f);
            // Right-hand edge of the right-most column.
            float rightX = float.MinValue;
            foreach (AbilityGridEntry e in grid.grid) rightX = Mathf.Max(rightX, e.rectTrans.anchoredPosition.x);
            float x = rightX + half + width * 1.2f;

            track = MakeBar("ScrollTrack", new Color(0.09f, 0.27f, 0.47f, 0.55f), width, height);
            track.anchoredPosition = new Vector2(x, (viewTop + viewBottom) / 2f);

            float visibleFraction = Mathf.Clamp01(height / (height + maxScroll));
            thumb = MakeBar("ScrollThumb", new Color(1f, 1f, 1f, 0.9f), width, height * visibleFraction);
            thumb.SetParent(track, false);
        }

        private RectTransform MakeBar(string name, Color color, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(transform, false);
            // Same anchoring as the ability icons, so the same coordinates line up.
            RectTransform reference = grid.grid[0].rectTrans;
            rt.anchorMin = reference.anchorMin;
            rt.anchorMax = reference.anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false; // we read the mouse ourselves, so the bar never blocks the game's own clicks
            return rt;
        }

        /// <summary>Grab the thumb and drag it, or click the bar to jump to that spot.</summary>
        private void HandleDrag(Mouse mouse)
        {
            if (track == null || thumb == null) return;
            Vector2 screen = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame
                && RectTransformUtility.RectangleContainsScreenPoint(track, screen, uiCamera))
            {
                dragging = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(thumb, screen, uiCamera, out Vector2 onThumb);
                // Grabbed the thumb: keep that spot under the mouse. Clicked the bar: centre the thumb there.
                dragGrabOffset = Mathf.Abs(onThumb.y) <= thumb.sizeDelta.y / 2f ? onThumb.y : 0f;
            }
            if (!mouse.leftButton.isPressed) dragging = false;
            if (!dragging) return;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(track, screen, uiCamera, out Vector2 onTrack);
            float travel = track.sizeDelta.y - thumb.sizeDelta.y;
            if (travel <= 0f) return;
            // Thumb centre: top of travel = scroll 0, bottom = max scroll.
            float centre = onTrack.y - dragGrabOffset;
            float t = Mathf.Clamp01((travel / 2f - centre) / travel);
            targetScroll = t * maxScroll;
            lastSelected = Mathf.Clamp(grid.SelectedIcon, 0, grid.grid.Length - 1); // don't snap back to the selection
        }

        private void LateUpdate()
        {
            if (grid == null || grid.grid == null) return;

            // Follow the selection when it changes.
            int selected = Mathf.Clamp(grid.SelectedIcon, 0, grid.grid.Length - 1);
            if (selected != lastSelected)
            {
                lastSelected = selected;
                float half = grid.entrySize * 0.5f;
                float y = baseY[selected] + targetScroll;
                if (y + half > viewTop) targetScroll -= (y + half) - viewTop;
                if (y - half < viewBottom) targetScroll += viewBottom - (y - half);
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                // Mouse wheel.
                if (grid.isActive)
                {
                    float wheel = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(wheel) > 0.01f) targetScroll -= Mathf.Sign(wheel) * grid.entrySize;
                }
                HandleDrag(mouse);
            }

            targetScroll = Mathf.Clamp(targetScroll, 0f, maxScroll);
            scroll = dragging ? targetScroll : Mathf.Lerp(scroll, targetScroll, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
            if (Mathf.Abs(scroll - targetScroll) < 0.1f) scroll = targetScroll;

            // Move the icons; hide the ones outside the panel.
            float edge = grid.entrySize * 0.45f;
            for (int i = 0; i < grid.grid.Length; i++)
            {
                RectTransform rt = grid.grid[i].rectTrans;
                float y = baseY[i] + scroll;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
                bool visible = y <= viewTop - edge + 0.5f && y >= viewBottom + edge - 0.5f;
                if (grid.grid[i].gameObject.activeSelf != visible) grid.grid[i].gameObject.SetActive(visible);
            }
            if (grid.selectionCircle != null)
            {
                grid.selectionCircle.anchoredPosition = grid.grid[selected].rectTrans.anchoredPosition;
            }

            // Scroll bar thumb.
            if (track != null && thumb != null)
            {
                float trackH = track.sizeDelta.y, thumbH = thumb.sizeDelta.y;
                float t = maxScroll > 0f ? scroll / maxScroll : 0f;
                thumb.anchorMin = thumb.anchorMax = new Vector2(0.5f, 0.5f);
                thumb.anchoredPosition = new Vector2(0f, (trackH - thumbH) / 2f - t * (trackH - thumbH));
            }
        }
    }

    [HarmonyPatch(typeof(AbilityGrid), "Awake")]
    internal static class AbilityGrid_Awake_ScrollPatch
    {
        [HarmonyPostfix]
        private static void Postfix(AbilityGrid __instance)
        {
            try { AbilityGridScroller.Attach(__instance); }
            catch (System.Exception e) { Plugin.Log.LogError("Could not make the ability picker scrollable: " + e); }
        }
    }
}
