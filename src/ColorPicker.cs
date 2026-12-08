using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Colour picker for your bopple.
    ///
    /// On the character select screen, click your bopple: a colour picker opens.
    /// - Click or drag in the big square to choose the colour, and on the bar for brightness.
    /// - "RGB" makes your bopple cycle through the rainbow.
    /// - The tick (or Esc, or clicking outside) closes it.
    ///
    /// How: each colour slot in the game is a "material" with a few colours in it (main colour,
    /// shading...). The picker shifts all of them to your colour, keeping the shading.
    /// Using the arrows to switch to another colour slot puts the old slot back to normal.
    ///
    /// This only changes how things look on your own screen (it is never part of the game's
    /// synced simulation). Online, other players see your normal colour.
    /// </summary>
    public static class BoppleColors
    {
        private class Saved
        {
            public readonly List<string> names = new List<string>();
            public readonly List<Color> colours = new List<Color>();
            public int reference; // the most colourful one: "the" colour of the slot
        }

        private class Custom
        {
            public Color colour;
            public bool rainbow;
        }

        private static readonly Dictionary<Material, Saved> originals = new Dictionary<Material, Saved>();
        private static readonly Dictionary<Material, Custom> customs = new Dictionary<Material, Custom>();

        private static Saved Original(Material m)
        {
            if (originals.TryGetValue(m, out Saved s)) return s;
            s = new Saved();
            Shader sh = m.shader;
            float best = -1f;
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                if (sh.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Color) continue;
                string name = sh.GetPropertyName(i);
                Color c = m.GetColor(name);
                s.names.Add(name);
                s.colours.Add(c);
                Color.RGBToHSV(c, out _, out float sat, out float val);
                if (sat * val > best) { best = sat * val; s.reference = s.names.Count - 1; }
            }
            AbilityRegistry.LogOnce("colprops:" + sh.name, $"Colour picker: shader '{sh.name}' colours: {string.Join(", ", s.names.ToArray())}");
            originals[m] = s;
            return s;
        }

        /// <summary>The slot's own colour (before any change).</summary>
        public static Color OriginalColour(Material m)
        {
            if (m == null) return Color.white;
            Saved s = Original(m);
            return s.colours.Count > 0 ? s.colours[s.reference] : Color.white;
        }

        /// <summary>The colour the slot has now: the one picked for it, or its own.</summary>
        public static Color CurrentColour(Material m)
            => m != null && customs.TryGetValue(m, out Custom c) ? c.colour : OriginalColour(m);

        public static bool IsRainbow(Material m) => m != null && customs.TryGetValue(m, out Custom c) && c.rainbow;

        public static void Set(PlayerColor slot, Color colour, bool rainbow)
        {
            foreach (Material m in new[] { slot.playerMaterial, slot.uiMaterial })
            {
                if (m == null) continue;
                customs[m] = new Custom { colour = colour, rainbow = rainbow };
                Recolour(m, colour);
            }
        }

        public static void Reset(PlayerColor slot)
        {
            foreach (Material m in new[] { slot.playerMaterial, slot.uiMaterial })
            {
                if (m == null || !customs.Remove(m)) continue;
                Saved s = Original(m);
                for (int i = 0; i < s.names.Count; i++) m.SetColor(s.names[i], s.colours[i]);
            }
        }

        /// <summary>Shift every colour in the material so its main colour becomes <paramref name="target"/>.</summary>
        private static void Recolour(Material m, Color target)
        {
            Saved s = Original(m);
            if (s.colours.Count == 0) return;
            Color.RGBToHSV(s.colours[s.reference], out float rh, out float rs, out float rv);
            Color.RGBToHSV(target, out float th, out float ts, out float tv);
            for (int i = 0; i < s.names.Count; i++)
            {
                Color o = s.colours[i];
                Color.RGBToHSV(o, out float h, out float sat, out float val);
                float nh = Mathf.Repeat(th + (h - rh), 1f);
                float ns = Mathf.Clamp01(sat * ts / Mathf.Max(rs, 0.05f));
                float nv = Mathf.Clamp01(val * tv / Mathf.Max(rv, 0.05f));
                Color n = Color.HSVToRGB(nh, ns, nv);
                n.a = o.a;
                m.SetColor(s.names[i], n);
            }
        }

        /// <summary>Called every frame: moves rainbow bopples along the rainbow.</summary>
        internal static void UpdateRainbows()
        {
            float hue = Mathf.Repeat(Time.unscaledTime * 0.3f, 1f);
            foreach (KeyValuePair<Material, Custom> kv in customs)
            {
                if (!kv.Value.rainbow || kv.Key == null) continue;
                Color.RGBToHSV(kv.Value.colour, out _, out float s, out float v);
                Recolour(kv.Key, Color.HSVToRGB(hue, Mathf.Max(s, 0.75f), Mathf.Max(v, 0.85f)));
            }
        }
    }

    /// <summary>Watches for clicks on bopples, runs the rainbow, and owns the picker window.</summary>
    public class ColorPickerRunner : MonoBehaviour
    {
        private static ColorPickerRunner instance;
        internal static bool IsOpen => instance != null && instance.window != null;

        private ColorPickerWindow window;

        internal static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("BoplExtraAbilities_ColorPicker");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ColorPickerRunner>();
        }

        private void Update()
        {
            BoppleColors.UpdateRainbows();
            if (window != null) return;

            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            Vector2 at = mouse.position.ReadValue();
            foreach (SelectColor sc in FindObjectsOfType<SelectColor>())
            {
                if (sc == null || !sc.isActiveAndEnabled || sc.character == null || !sc.character.gameObject.activeInHierarchy) continue;
                RectTransform rt = sc.character.rectTransform;
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, at, CameraFor(rt)))
                {
                    window = ColorPickerWindow.Open(sc);
                    AudioManager.Get()?.Play("accept");
                    return;
                }
            }
        }

        private static Camera CameraFor(RectTransform rt)
        {
            Canvas c = rt.GetComponentInParent<Canvas>();
            if (c == null) return null;
            c = c.rootCanvas;
            return c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        }
    }

    /// <summary>The picker window itself (built in code, drawn on top of everything).</summary>
    public class ColorPickerWindow : MonoBehaviour
    {
        private SelectColor target;
        private PlayerColor slot;
        private float hue, sat, val;
        private bool rainbow;

        private RectTransform panel, square, bar, rgbButton, doneButton;
        private RectTransform squareCursor, barCursor;
        private Image preview, barImage;
        private Image rgbOutline;
        private Texture2D barTex;
        private enum Drag { None, Square, Bar }
        private Drag dragging;

        internal static ColorPickerWindow Open(SelectColor sc)
        {
            var go = new GameObject("ColorPickerWindow");
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            go.AddComponent<GraphicRaycaster>(); // so clicks on the window don't reach the menu behind it
            var w = go.AddComponent<ColorPickerWindow>();
            w.Build(sc);
            return w;
        }

        private void Build(SelectColor sc)
        {
            target = sc;
            slot = sc.playerColors[sc.selectedIndex];
            rainbow = BoppleColors.IsRainbow(slot.playerMaterial);
            Color start = slot.playerMaterial != null ? BoppleColors.CurrentColour(slot.playerMaterial) : Color.red;
            Color.RGBToHSV(start, out hue, out sat, out val);

            float u = Screen.height / 100f; // layout unit

            Image dim = MakeImage("Dim", transform, new Color(0f, 0f, 0f, 0.55f));
            Stretch(dim.rectTransform);

            // White border, then the blue panel on top of it.
            panel = MakeImage("Border", transform, Color.white).rectTransform;
            panel.sizeDelta = new Vector2(67 * u, 49 * u);
            MakeImage("Panel", panel, new Color(0.09f, 0.27f, 0.47f, 1f)).rectTransform.sizeDelta = new Vector2(66 * u, 48 * u);

            // Hue (left to right) and colour strength (bottom to top).
            Image sq = MakeImage("Colours", panel, Color.white);
            sq.sprite = MakeSquareSprite();
            square = sq.rectTransform;
            square.sizeDelta = new Vector2(38 * u, 38 * u);
            square.anchoredPosition = new Vector2(-12 * u, 0f);
            squareCursor = MakeRing("SquareCursor", square, 3.2f * u);

            // Brightness.
            barImage = MakeImage("Brightness", panel, Color.white);
            barTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            barImage.sprite = Sprite.Create(barTex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f));
            bar = barImage.rectTransform;
            bar.sizeDelta = new Vector2(5 * u, 38 * u);
            bar.anchoredPosition = new Vector2(11.5f * u, 0f);
            barCursor = MakeImage("BarCursor", bar, Color.white).rectTransform;
            barCursor.sizeDelta = new Vector2(7 * u, 0.9f * u);

            // Preview of the chosen colour.
            preview = MakeImage("Preview", panel, Color.white);
            preview.sprite = IconPainter.PaintDisc(100f);
            preview.rectTransform.sizeDelta = new Vector2(12 * u, 12 * u);
            preview.rectTransform.anchoredPosition = new Vector2(24 * u, 11 * u);

            // RGB (rainbow) button.
            rgbOutline = MakeImage("RgbOutline", panel, Color.white);
            rgbOutline.rectTransform.sizeDelta = new Vector2(15 * u, 7 * u);
            rgbOutline.rectTransform.anchoredPosition = new Vector2(24 * u, -3 * u);
            Image rgb = MakeImage("Rgb", panel, Color.white);
            rgb.sprite = MakeRgbSprite();
            rgbButton = rgb.rectTransform;
            rgbButton.sizeDelta = new Vector2(14 * u, 6 * u);
            rgbButton.anchoredPosition = rgbOutline.rectTransform.anchoredPosition;

            // Done (tick) button.
            Image done = MakeImage("Done", panel, Color.white);
            done.sprite = MakeTickSprite();
            doneButton = done.rectTransform;
            doneButton.sizeDelta = new Vector2(14 * u, 6 * u);
            doneButton.anchoredPosition = new Vector2(24 * u, -13 * u);

            Refresh(apply: false);
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            Keyboard keys = Keyboard.current;
            if (target == null || !target.isActiveAndEnabled || (keys != null && keys.escapeKey.wasPressedThisFrame))
            {
                Close();
                return;
            }
            if (keys != null && (keys.enterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame))
            {
                Close();
                return;
            }
            if (mouse == null) return;
            Vector2 at = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (Inside(square, at)) dragging = Drag.Square;
                else if (Inside(bar, at)) dragging = Drag.Bar;
                else if (Inside(rgbButton, at))
                {
                    rainbow = !rainbow;
                    AudioManager.Get()?.Play("navigateMenu");
                    Refresh(apply: true);
                }
                else if (Inside(doneButton, at) || !Inside(panel, at))
                {
                    Close();
                    return;
                }
            }
            if (!mouse.leftButton.isPressed) dragging = Drag.None;

            if (dragging != Drag.None)
            {
                RectTransform r = dragging == Drag.Square ? square : bar;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(r, at, null, out Vector2 local);
                float x = Mathf.Clamp01(local.x / r.rect.width + 0.5f);
                float y = Mathf.Clamp01(local.y / r.rect.height + 0.5f);
                if (dragging == Drag.Square) { hue = x; sat = y; if (val < 0.15f) val = 1f; }
                else val = y;
                Refresh(apply: true);
            }

            if (rainbow) preview.color = Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.3f, 1f), Mathf.Max(sat, 0.75f), Mathf.Max(val, 0.85f));
        }

        private void Refresh(bool apply)
        {
            Color c = Color.HSVToRGB(hue, sat, val);
            preview.color = c;
            squareCursor.anchoredPosition = new Vector2((hue - 0.5f) * square.rect.width, (sat - 0.5f) * square.rect.height);
            barCursor.anchoredPosition = new Vector2(0f, (val - 0.5f) * bar.rect.height);
            for (int i = 0; i < 64; i++) barTex.SetPixel(0, i, Color.HSVToRGB(hue, sat, i / 63f));
            barTex.Apply();
            rgbOutline.color = rainbow ? Color.white : new Color(1f, 1f, 1f, 0.15f);
            if (apply) BoppleColors.Set(slot, c, rainbow);
        }

        private void Close()
        {
            AudioManager.Get()?.Play("return");
            Destroy(gameObject);
        }

        // ------------------------------------------------------------ building blocks

        private static bool Inside(RectTransform r, Vector2 screen) => RectTransformUtility.RectangleContainsScreenPoint(r, screen, null);

        private static Image MakeImage(string name, Transform parent, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = colour;
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static RectTransform MakeRing(string name, Transform parent, float size)
        {
            Image img = MakeImage(name, parent, Color.white);
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - n / 2f) * (x + 0.5f - n / 2f) + (y + 0.5f - n / 2f) * (y + 0.5f - n / 2f));
                    float ring = Mathf.Abs(d - n * 0.36f);
                    Color c = ring < 1.6f ? Color.white : ring < 3.2f ? Color.black : Color.clear;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            img.sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img.rectTransform;
        }

        private static Sprite MakeSquareSprite()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    tex.SetPixel(x, y, Color.HSVToRGB(x / (n - 1f), y / (n - 1f), 1f));
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        // A tiny pixel font, just for "RGB".
        private static readonly string[] LetterR = { "11110", "10001", "10001", "11110", "10100", "10010", "10001" };
        private static readonly string[] LetterG = { "01110", "10001", "10000", "10111", "10001", "10001", "01111" };
        private static readonly string[] LetterB = { "11110", "10001", "10001", "11110", "10001", "10001", "11110" };

        private static Sprite MakeRgbSprite()
        {
            const int w = 140, h = 60, scale = 6;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, y, Color.HSVToRGB(x / (float)w, 0.75f, 0.95f));
            string[][] letters = { LetterR, LetterG, LetterB };
            int textW = (3 * 5 + 2 * 2) * scale;
            int ox = (w - textW) / 2, oy = (h - 7 * scale) / 2;
            for (int l = 0; l < 3; l++)
                for (int row = 0; row < 7; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (letters[l][row][col] != '1') continue;
                        int bx = ox + (l * 7 + col) * scale, by = oy + (6 - row) * scale;
                        for (int py = 0; py < scale; py++)
                            for (int px = 0; px < scale; px++)
                            {
                                tex.SetPixel(bx + px + 2, by + py - 2, new Color(0f, 0f, 0f, 0.6f)); // shadow
                            }
                    }
            for (int l = 0; l < 3; l++)
                for (int row = 0; row < 7; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (letters[l][row][col] != '1') continue;
                        int bx = ox + (l * 7 + col) * scale, by = oy + (6 - row) * scale;
                        for (int py = 0; py < scale; py++)
                            for (int px = 0; px < scale; px++)
                                tex.SetPixel(bx + px, by + py, Color.white);
                    }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        private static Sprite MakeTickSprite()
        {
            const int w = 140, h = 60;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color green = new Color(0.25f, 0.75f, 0.35f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Min(Seg(x, y, 52, 30, 64, 16), Seg(x, y, 64, 16, 90, 46));
                    tex.SetPixel(x, y, d < 5f ? Color.white : green);
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        private static float Seg(float x, float y, float ax, float ay, float bx, float by)
        {
            float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            float ex = px - dx * t, ey = py - dy * t;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }
    }

    // ------------------------------------------------------------------ hooks

    [HarmonyPatch(typeof(SelectColor), nameof(SelectColor.Awake))]
    internal static class SelectColor_Awake_Patch
    {
        [HarmonyPostfix]
        private static void Postfix() => ColorPickerRunner.Ensure();
    }

    /// <summary>Switching to another colour slot with the arrows puts the old slot back to normal.</summary>
    [HarmonyPatch(typeof(SelectColor), nameof(SelectColor.Move))]
    internal static class SelectColor_Move_Patch
    {
        [HarmonyPrefix]
        private static bool Prefix(SelectColor __instance)
        {
            if (ColorPickerRunner.IsOpen) return false; // don't change slot while the picker is open
            try { BoppleColors.Reset(__instance.playerColors[__instance.selectedIndex]); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("colreset", "Colour reset error: " + e); }
            return true;
        }
    }
}
