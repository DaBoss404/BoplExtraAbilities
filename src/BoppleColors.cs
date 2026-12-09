using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Custom bopple colours (picked in the colour picker), and sharing them online.
    ///
    /// The game has a fixed list of colours. Each one is a "material" whose main colour is stored
    /// as "_ShadowColor". A custom colour simply changes that value, for the colour you're using.
    /// Each player in a lobby has a different colour from the list, so this only affects you.
    ///
    /// Online: your custom colours are written into your Steam lobby info
    /// (only you can write yours). Everyone running this mod reads the others' and applies them
    /// on their own screen, so your friends see your colour too. It's only looks: it never
    /// touches the synced game simulation, so it can't cause desyncs.
    /// </summary>
    public static class BoppleColors
    {
        public const string MainColour = "_ShadowColor";
        private const string LobbyKey = "bea_colours";

        private class Custom
        {
            public Color colour;
            public bool rainbow;
            public bool local; // picked on this computer (as opposed to received from a friend)
        }

        private static PlayerColors palette;
        private static readonly Dictionary<int, Custom> customs = new Dictionary<int, Custom>();
        private static readonly Dictionary<Material, Color> originals = new Dictionary<Material, Color>();
        private static readonly Dictionary<ulong, HashSet<int>> fromFriends = new Dictionary<ulong, HashSet<int>>();

        // Copies of a colour's material that the game made during a match (found by name),
        // so rainbow and custom colours reach them too.
        private static readonly Dictionary<int, HashSet<Material>> copies = new Dictionary<int, HashSet<Material>>();
        private static float nextScan;

        // UI copies of the character select pictures (see RefreshMenuPictures).
        private static readonly Dictionary<int, Material> menuMaterials = new Dictionary<int, Material>();

        private static bool publishPending;
        private static float nextPublish, nextRead;
        private static string lastPublished = "";

        internal static void RememberPalette(PlayerColors p)
        {
            if (p != null) palette = p;
        }

        private static PlayerColors Palette
        {
            get
            {
                if (palette == null)
                {
                    foreach (PlayerColors p in Resources.FindObjectsOfTypeAll<PlayerColors>())
                        if (p != null && p.playerColors != null && p.playerColors.Length > 0) { palette = p; break; }
                }
                return palette;
            }
        }

        private static bool ValidSlot(int i) => Palette != null && i >= 0 && i < Palette.Length;

        private static Color Original(Material m)
        {
            if (m == null) return Color.white;
            if (!originals.TryGetValue(m, out Color c))
            {
                c = m.GetColor(MainColour);
                originals[m] = c;
                AbilityRegistry.LogOnce("colshader:" + m.shader.name,
                    $"Colour picker: material '{m.name}' (shader '{m.shader.name}') has {MainColour}: {m.HasProperty(MainColour)}, colour {c}.");
            }
            return c;
        }

        public static Color CurrentColour(int slot)
        {
            if (customs.TryGetValue(slot, out Custom c)) return c.colour;
            return ValidSlot(slot) ? Original(Palette[slot].playerMaterial) : Color.red;
        }

        public static bool IsRainbow(int slot) => customs.TryGetValue(slot, out Custom c) && c.rainbow;

        public static void Set(int slot, Color colour, bool rainbow, bool local)
        {
            if (!ValidSlot(slot)) return;
            customs[slot] = new Custom { colour = colour, rainbow = rainbow, local = local };
            Apply(slot, colour);
            if (local) publishPending = true;
        }

        public static void Reset(int slot, bool local)
        {
            if (!customs.TryGetValue(slot, out Custom c)) return;
            if (local != c.local) return; // don't undo a friend's colour from here, or ours from the network
            customs.Remove(slot);
            if (ValidSlot(slot))
            {
                PlayerColor pc = Palette[slot];
                foreach (Material m in new[] { pc.playerMaterial, pc.uiMaterial })
                    if (m != null && originals.TryGetValue(m, out Color o)) SetMain(m, o);
                if (copies.TryGetValue(slot, out HashSet<Material> cs))
                {
                    Color o = Original(pc.playerMaterial);
                    foreach (Material m in cs) if (m != null) SetMain(m, o);
                    copies.Remove(slot);
                }
                RefreshMenuPictures(slot, restore: true);
            }
            if (local) publishPending = true;
        }

        private static void Apply(int slot, Color colour)
        {
            PlayerColor pc = Palette[slot];
            foreach (Material m in new[] { pc.playerMaterial, pc.uiMaterial })
            {
                if (m == null) continue;
                Original(m);
                SetMain(m, colour);
            }
            if (copies.TryGetValue(slot, out HashSet<Material> cs))
                foreach (Material m in cs) if (m != null) SetMain(m, colour);
            RefreshMenuPictures(slot, restore: false);
        }

        private static void SetMain(Material m, Color c)
        {
            c.a = 1f;
            m.SetColor(MainColour, c);
        }

        /// <summary>
        /// Menus can keep their own copy of a picture's material, which wouldn't see the change,
        /// so the character select pictures of that colour get a fresh copy each time.
        /// </summary>
        private static void RefreshMenuPictures(int slot, bool restore)
        {
            PlayerColor pc = Palette[slot];
            Material source = pc.uiMaterial;
            // If the menu's material doesn't use the main colour setting, use the in-game one,
            // which does (the same one the bopple uses in matches).
            if (source == null || !source.HasProperty(MainColour)) source = pc.playerMaterial;
            if (source == null) return;

            var showing = new List<SelectColor>();
            foreach (SelectColor sc in Object.FindObjectsOfType<SelectColor>())
                if (sc != null && sc.selectedIndex == slot && sc.playerColors == Palette) showing.Add(sc);
            if (showing.Count == 0 && !restore) return; // not on the character select screen

            menuMaterials.TryGetValue(slot, out Material old);
            Material fresh = null;
            if (!restore)
            {
                fresh = new Material(source) { name = source.name + " (custom)" };
                menuMaterials[slot] = fresh;
            }
            else menuMaterials.Remove(slot);

            foreach (SelectColor sc in showing)
            {
                foreach (Image img in new[] { sc.character, sc.wobbleCharacter, sc.readyCharacter })
                {
                    if (img == null) continue;
                    img.material = restore ? pc.uiMaterial : fresh;
                    img.SetMaterialDirty();
                }
            }
            if (old != null) Object.Destroy(old);
        }

        /// <summary>Every frame: rainbows, and sharing colours online.</summary>
        internal static void Tick()
        {
            if (customs.Count > 0 && Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                try { FindCopies(); }
                catch (System.Exception e) { AbilityRegistry.LogOnce("colscan", "Colour copy scan failed: " + e); }
            }

            float hue = Mathf.Repeat(Time.unscaledTime * 0.3f, 1f);
            foreach (KeyValuePair<int, Custom> kv in customs)
            {
                if (!kv.Value.rainbow || !ValidSlot(kv.Key)) continue;
                Color.RGBToHSV(kv.Value.colour, out _, out float s, out float v);
                Apply(kv.Key, Color.HSVToRGB(hue, Mathf.Max(s, 0.75f), Mathf.Max(v, 0.85f)));
            }

            try { SyncOnline(); }
            catch (System.Exception e) { AbilityRegistry.LogOnce("colsync", "Sharing colours online failed: " + e); }
        }

        /// <summary>
        /// During a match the game may use copies of a colour's material ("Name (Instance)").
        /// Find those for every custom colour, so they change too.
        /// </summary>
        private static void FindCopies()
        {
            if (Palette == null) return;
            var names = new Dictionary<string, int>();
            foreach (int slot in customs.Keys)
            {
                if (!ValidSlot(slot)) continue;
                PlayerColor pc = Palette[slot];
                if (pc.playerMaterial != null) names[pc.playerMaterial.name] = slot;
                if (pc.uiMaterial != null) names[pc.uiMaterial.name] = slot;
            }
            if (names.Count == 0) return;

            void Consider(Material m)
            {
                if (m == null) return;
                string n = m.name;
                while (n.EndsWith(" (Instance)")) n = n.Substring(0, n.Length - " (Instance)".Length);
                if (!names.TryGetValue(n, out int slot)) return;
                PlayerColor pc = Palette[slot];
                if (m == pc.playerMaterial || m == pc.uiMaterial) return;
                if (!copies.TryGetValue(slot, out HashSet<Material> set)) copies[slot] = set = new HashSet<Material>();
                if (set.Add(m) && customs.TryGetValue(slot, out Custom c) && !c.rainbow) SetMain(m, c.colour);
            }

            foreach (Renderer r in Object.FindObjectsOfType<Renderer>()) Consider(r.sharedMaterial);
            foreach (Image img in Object.FindObjectsOfType<Image>()) Consider(img.material);
            foreach (Player p in PlayerHandler.Get()?.PlayerList() ?? new List<Player>()) Consider(p?.Color);
        }

        // ------------------------------------------------------------------ online

        private static bool InLobby()
        {
            if (!SteamClient.IsValid || SteamManager.instance == null) return false;
            return SteamManager.instance.currentLobby.Id.Value != 0;
        }

        private static void SyncOnline()
        {
            if (!InLobby()) return;
            var lobby = SteamManager.instance.currentLobby;

            // Publish ours (when changed, at most twice a second).
            if (publishPending && Time.unscaledTime >= nextPublish)
            {
                publishPending = false;
                nextPublish = Time.unscaledTime + 0.5f;
                string data = Encode();
                if (data != lastPublished)
                {
                    lobby.SetMemberData(LobbyKey, data);
                    lastPublished = data;
                }
            }

            // Read everyone else's, once a second.
            if (Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 1f;
            var seen = new HashSet<ulong>();
            foreach (Friend f in lobby.Members)
            {
                if (f.IsMe) continue;
                ulong id = f.Id.Value;
                seen.Add(id);
                Receive(id, lobby.GetMemberData(f, LobbyKey));
            }
            // Friends who left: put their colours back.
            foreach (ulong gone in new List<ulong>(fromFriends.Keys))
                if (!seen.Contains(gone)) Receive(gone, "");
        }

        /// <summary>"slot,r,g,b,rainbow;slot,r,g,b,rainbow" for our own custom colours.</summary>
        private static string Encode()
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<int, Custom> kv in customs)
            {
                if (!kv.Value.local || !ValidSlot(kv.Key)) continue;
                if (sb.Length > 0) sb.Append(';');
                Color c = kv.Value.colour;
                sb.Append(Palette[kv.Key].colorIndex.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(c.r.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                  .Append(c.g.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                  .Append(c.b.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                  .Append(kv.Value.rainbow ? '1' : '0');
            }
            return sb.ToString();
        }

        private static void Receive(ulong friend, string data)
        {
            if (!fromFriends.TryGetValue(friend, out HashSet<int> had)) fromFriends[friend] = had = new HashSet<int>();
            var now = new HashSet<int>();
            if (!string.IsNullOrEmpty(data))
            {
                foreach (string entry in data.Split(';'))
                {
                    string[] p = entry.Split(',');
                    if (p.Length != 5) continue;
                    if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int colorIndex)) continue;
                    int slot = SlotOfColorIndex(colorIndex);
                    if (slot < 0) continue;
                    if (customs.TryGetValue(slot, out Custom mine) && mine.local) continue; // that's ours
                    float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r);
                    float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float g);
                    float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float b);
                    bool rainbow = p[4] == "1";
                    now.Add(slot);
                    Color c = new Color(r, g, b);
                    if (!customs.TryGetValue(slot, out Custom cur) || cur.colour != c || cur.rainbow != rainbow)
                        Set(slot, c, rainbow, local: false);
                }
            }
            foreach (int slot in had)
                if (!now.Contains(slot)) Reset(slot, local: false);
            fromFriends[friend] = now;
            if (now.Count == 0 && string.IsNullOrEmpty(data)) fromFriends.Remove(friend);
        }

        private static int SlotOfColorIndex(int colorIndex)
        {
            if (Palette == null) return -1;
            for (int i = 0; i < Palette.Length; i++)
                if (Palette[i].colorIndex == colorIndex) return i;
            return -1;
        }
    }
}
