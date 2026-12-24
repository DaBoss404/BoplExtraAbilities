using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Networking;
// (online sharing is in SoundboardNet.cs)

namespace BoplExtraAbilities
{
    /// <summary>
    /// The soundboard: up to 5 of your own MP3 sounds, each played with a key (or controller
    /// button) you choose. Press F8 (changeable) to open its window, where you add sounds
    /// ("Add Sound" opens a file picker), set their keys, change the volume and remove them.
    ///
    /// Sounds are copied into BepInEx\config\BoplExtraAbilities_Sounds, and the names and keys
    /// are saved in BepInEx\config\BoplExtraAbilities.Soundboard.cfg, so they're still there
    /// next time you play. In an online lobby, friends hear your sounds too (see SoundboardNet.cs).
    /// Nothing here touches the game's simulation.
    /// </summary>
    public class Soundboard : MonoBehaviour
    {
        public const int Slots = 5;

        private static Soundboard instance;

        internal static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("BoplExtraAbilities_Soundboard");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Soundboard>();
        }

        internal static void SafeEnsure()
        {
            try { Ensure(); }
            catch (Exception e) { AbilityRegistry.LogOnce("sbStart", "The soundboard couldn't start: " + e); }
        }

        private bool saidRunning, saidDrawing;

        private void OnDestroy()
        {
            Plugin.Log.LogWarning("Soundboard was removed by the game; it will come back when a menu opens.");
        }

        // ------------------------------------------------------------ saved settings

        private ConfigFile config;
        private readonly ConfigEntry<string>[] names = new ConfigEntry<string>[Slots];
        private readonly ConfigEntry<string>[] files = new ConfigEntry<string>[Slots];
        private readonly ConfigEntry<string>[] keys = new ConfigEntry<string>[Slots];
        private ConfigEntry<string> openKey;
        private ConfigEntry<float> volume;
        private ConfigEntry<bool> hearFriends;

        /// <summary>Whether to play the sounds friends in your lobby play.</summary>
        internal bool HearFriends => hearFriends.Value;

        // Your sounds' files and fingerprints, for sharing with friends online.
        private readonly byte[][] bytes = new byte[Slots][];
        private readonly string[] fingerprints = new string[Slots];

        private readonly AudioClip[] clips = new AudioClip[Slots];
        private AudioSource player;

        internal static string SoundFolder => Path.Combine(Paths.ConfigPath, "BoplExtraAbilities_Sounds");

        private void Awake()
        {
            config = new ConfigFile(Path.Combine(Paths.ConfigPath, "BoplExtraAbilities.Soundboard.cfg"), true);
            for (int i = 0; i < Slots; i++)
            {
                string section = "Sound " + (i + 1);
                names[i] = config.Bind(section, "Name", "", "Name shown in the soundboard.");
                files[i] = config.Bind(section, "File", "", "The copied MP3 (inside BoplExtraAbilities_Sounds).");
                keys[i] = config.Bind(section, "Key", "kb:F" + (i + 1), "Key or button that plays it (set it in the soundboard window).");
            }
            openKey = config.Bind("Soundboard", "OpenKey", "kb:F8", "Key that opens and closes the soundboard window.");
            volume = config.Bind("Soundboard", "Volume", 1f, "Soundboard volume, 0 to 1 (the game's own volume settings also apply).");
            hearFriends = config.Bind("Soundboard", "HearFriends", true, "Play the sounds that friends in your online lobby play.");

            player = gameObject.AddComponent<AudioSource>();
            player.playOnAwake = false;
            player.spatialBlend = 0f;
            player.ignoreListenerPause = true;

            for (int i = 0; i < Slots; i++)
                if (!string.IsNullOrEmpty(files[i].Value)) StartCoroutine(Load(i, Path.Combine(SoundFolder, files[i].Value), false));
        }

        // ------------------------------------------------------------ keys

        private bool open;
        private int waitingForKey = -2; // -2: no; -1: the open key; 0..4: a sound's key
        private string message = "";
        private float messageUntil;
        private bool messageIsError;

        private void Update()
        {
            if (!saidRunning)
            {
                saidRunning = true;
                Plugin.Log.LogInfo($"Soundboard is running (keyboard found: {Keyboard.current != null}). Press F8 or F10, or click the Soundboard button.");
            }
            if (pickerDone) FinishPicking();
            SoundboardNet.Tick(this);

            if (waitingForKey != -2)
            {
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    // Esc: no key for this one.
                    if (waitingForKey >= 0) keys[waitingForKey].Value = "";
                    waitingForKey = -2;
                    return;
                }
                string pressed = AnyPressed();
                if (pressed != null)
                {
                    if (waitingForKey == -1) openKey.Value = pressed;
                    else keys[waitingForKey].Value = pressed;
                    waitingForKey = -2;
                }
                return;
            }

            // F8 (or your chosen key) opens it; F10 always does too, in case F8 is a media key.
            if (WasPressed(openKey.Value) || (Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame) || LegacyOpenPressed()) open = !open;
            for (int i = 0; i < Slots; i++)
                if (clips[i] != null && WasPressed(keys[i].Value)) Play(i);
        }

        /// <summary>The first key or controller button pressed this frame, as "kb:Name" or "pad:name".</summary>
        private static string AnyPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
                foreach (KeyControl k in kb.allKeys)
                    if (k != null && k.wasPressedThisFrame && k.keyCode != Key.Escape) return "kb:" + k.keyCode;
            foreach (Gamepad pad in Gamepad.all)
                foreach (InputControl c in pad.allControls)
                    if (c is ButtonControl b && b.wasPressedThisFrame && !b.synthetic && b.parent == pad) return "pad:" + b.name;
            return null;
        }

        private static bool WasPressed(string binding)
        {
            if (string.IsNullOrEmpty(binding)) return false;
            if (binding.StartsWith("kb:"))
            {
                Keyboard kb = Keyboard.current;
                if (kb == null) return false;
                try
                {
                    Key key = (Key)Enum.Parse(typeof(Key), binding.Substring(3));
                    return kb[key].wasPressedThisFrame;
                }
                catch { return false; }
            }
            if (binding.StartsWith("pad:"))
            {
                string name = binding.Substring(4);
                foreach (Gamepad pad in Gamepad.all)
                    if (pad.TryGetChildControl<ButtonControl>(name) is ButtonControl b && b.wasPressedThisFrame) return true;
            }
            return false;
        }

        /// <summary>Backup for F8 / F10 through Unity's older keyboard input (if the newer one isn't working).</summary>
        private bool legacyBroken;
        private bool LegacyOpenPressed()
        {
            if (legacyBroken || Keyboard.current != null) return false;
            try { return Input.GetKeyDown(KeyCode.F8) || Input.GetKeyDown(KeyCode.F10); }
            catch { legacyBroken = true; return false; }
        }

        private static string KeyLabel(string binding)
        {
            if (string.IsNullOrEmpty(binding)) return "none";
            if (binding.StartsWith("kb:")) return binding.Substring(3);
            if (binding.StartsWith("pad:")) return "Pad " + binding.Substring(4);
            return binding;
        }

        // ------------------------------------------------------------ playing

        /// <summary>Plays one of your sounds, here and for friends in your lobby.</summary>
        private void Play(int slot)
        {
            AudioClip clip = clips[slot];
            if (clip == null) return;
            PlayClip(clip);
            SoundboardNet.BroadcastPlay(fingerprints[slot]);
        }

        /// <summary>Plays a sound on this computer only.</summary>
        internal void PlayClip(AudioClip clip)
        {
            if (clip == null) return;
            float v = Mathf.Clamp01(volume.Value);
            AudioManager am = AudioManager.Get();
            if (am != null && am.settings != null) v *= am.currentMasterVolume * am.sfxVolume;
            player.PlayOneShot(clip, v);
        }

        /// <summary>A friend played a sound that's also one of ours.</summary>
        internal void PlayOwn(string fingerprint)
        {
            for (int i = 0; i < Slots; i++) if (fingerprints[i] == fingerprint) { PlayClip(clips[i]); return; }
        }

        /// <summary>Fingerprints of our sounds that can be shared online.</summary>
        internal System.Collections.Generic.List<string> SharedFingerprints()
        {
            var list = new System.Collections.Generic.List<string>();
            for (int i = 0; i < Slots; i++)
                if (clips[i] != null && fingerprints[i] != null && !list.Contains(fingerprints[i])) list.Add(fingerprints[i]);
            return list;
        }

        /// <summary>The MP3 of one of our shareable sounds, or null.</summary>
        internal byte[] SharedBytes(string fingerprint)
        {
            for (int i = 0; i < Slots; i++) if (fingerprints[i] == fingerprint && clips[i] != null) return bytes[i];
            return null;
        }

        /// <summary>Loads a sound received from a friend.</summary>
        internal void LoadReceived(string fingerprint, string path)
        {
            StartCoroutine(LoadClip(path, clip => SoundboardNet.Loaded(this, fingerprint, clip)));
        }

        // ------------------------------------------------------------ adding sounds

        private void AddSound()
        {
            int slot = FreeSlot();
            if (slot < 0) { Say("All 5 sound slots are full. Remove one first.", true); return; }
            if (picking) return;
            StartPicker();
        }

        private int FreeSlot()
        {
            for (int i = 0; i < Slots; i++) if (string.IsNullOrEmpty(files[i].Value)) return i;
            return -1;
        }

        private void FinishPicking()
        {
            pickerDone = false;
            picking = false;
            string path = pickedPath;
            pickedPath = null;
            if (string.IsNullOrEmpty(path)) return; // cancelled

            if (!IsMp3(path)) { Say("File not compatible. Please pick an MP3 file.", true); return; }
            int slot = FreeSlot();
            if (slot < 0) { Say("All 5 sound slots are full. Remove one first.", true); return; }

            try
            {
                Directory.CreateDirectory(SoundFolder);
                string stored = "sound" + (slot + 1) + "_" + DateTime.Now.Ticks + ".mp3";
                File.Copy(path, Path.Combine(SoundFolder, stored), true);
                StartCoroutine(Load(slot, Path.Combine(SoundFolder, stored), true, stored, Path.GetFileNameWithoutExtension(path)));
            }
            catch (Exception e)
            {
                Say("Couldn't copy that file: " + e.Message, true);
            }
        }

        /// <summary>An MP3 is a .mp3 file that starts with an ID3 tag or an MP3 frame.</summary>
        private static bool IsMp3(string path)
        {
            try
            {
                if (!string.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase)) return false;
                var head = new byte[3];
                using (FileStream f = File.OpenRead(path))
                {
                    if (f.Read(head, 0, 3) < 3) return false;
                }
                return LooksLikeMp3(head);
            }
            catch { return false; }
        }

        internal static bool LooksLikeMp3(byte[] head)
        {
            if (head == null || head.Length < 3) return false;
            bool id3 = head[0] == (byte)'I' && head[1] == (byte)'D' && head[2] == (byte)'3';
            bool frame = head[0] == 0xFF && (head[1] & 0xE0) == 0xE0;
            return id3 || frame;
        }

        /// <summary>Loads an MP3 file into a sound the game can play (null if it can't).</summary>
        private IEnumerator LoadClip(string path, Action<AudioClip> done)
        {
            AudioClip clip = null;
            if (File.Exists(path))
            {
                string uri = new Uri(path).AbsoluteUri;
                using (UnityWebRequest req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.MPEG))
                {
                    ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        try { clip = DownloadHandlerAudioClip.GetContent(req); } catch { clip = null; }
                    }
                }
                if (clip != null && clip.length <= 0f) clip = null;
            }
            done(clip);
        }

        private IEnumerator Load(int slot, string path, bool isNew, string storedName = null, string displayName = null)
        {
            if (!File.Exists(path))
            {
                if (!isNew) { files[slot].Value = ""; names[slot].Value = ""; }
                yield break;
            }
            AudioClip clip = null;
            yield return LoadClip(path, c => clip = c);
            if (clip == null)
            {
                if (isNew)
                {
                    Say("File not compatible. That MP3 couldn't be played.", true);
                    try { File.Delete(path); } catch { }
                }
                else Plugin.Log.LogWarning($"Soundboard: couldn't load '{path}'.");
                yield break;
            }
            clip.name = displayName ?? names[slot].Value;
            clips[slot] = clip;

            // Keep the file to share with friends online (if it isn't too big).
            bytes[slot] = null;
            fingerprints[slot] = null;
            bool tooBig = false;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (data.Length <= SoundboardNet.MaxShareBytes)
                {
                    bytes[slot] = data;
                    fingerprints[slot] = SoundboardNet.Fingerprint(data);
                }
                else tooBig = true;
            }
            catch { }

            if (isNew)
            {
                files[slot].Value = storedName;
                names[slot].Value = displayName;
                Say($"Added \"{displayName}\". Its key is {KeyLabel(keys[slot].Value)}."
                    + (tooBig ? " (It's over 2 MB, so only you will hear it.)" : ""), false);
            }
        }

        private void Remove(int slot)
        {
            string stored = files[slot].Value;
            clips[slot] = null;
            bytes[slot] = null;
            fingerprints[slot] = null;
            files[slot].Value = "";
            names[slot].Value = "";
            if (!string.IsNullOrEmpty(stored))
            {
                try { File.Delete(Path.Combine(SoundFolder, stored)); } catch { }
            }
        }

        private void Say(string text, bool error)
        {
            message = text;
            messageIsError = error;
            messageUntil = Time.unscaledTime + 6f;
            if (error) Plugin.Log.LogInfo("Soundboard: " + text);
        }

        // ------------------------------------------------------------ the window

        private Rect windowRect = new Rect(30, 30, 520, 0);
        private GUIStyle title, red, green;

        private void OnGUI()
        {
            if (!saidDrawing)
            {
                saidDrawing = true;
                Plugin.Log.LogInfo("Soundboard button is being drawn (top-right corner, in the menus).");
            }
            if (!open)
            {
                // In the menus, a small button in the corner opens the soundboard.
                if (InMenus())
                {
                    GUI.matrix = Matrix4x4.identity;
                    float s = Mathf.Max(1f, Screen.height / 720f);
                    if (GUI.Button(new Rect(Screen.width - 150 * s - 10, 10, 150 * s, 32 * s), "Soundboard (F8)")) open = true;
                }
                return;
            }
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
                red = new GUIStyle(GUI.skin.label) { wordWrap = true };
                red.normal.textColor = new Color(1f, 0.4f, 0.4f);
                green = new GUIStyle(GUI.skin.label) { wordWrap = true };
                green.normal.textColor = new Color(0.5f, 1f, 0.5f);
            }
            // Bigger on big screens.
            float scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            windowRect = GUILayout.Window(0x5B0A2D, windowRect, DrawWindow, "Soundboard", GUILayout.Width(520));
        }

        private void DrawWindow(int id)
        {
            GUILayout.Label("Soundboard", title);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Volume", GUILayout.Width(60));
            float v = GUILayout.HorizontalSlider(volume.Value, 0f, 1f, GUILayout.Width(300));
            if (Mathf.Abs(v - volume.Value) > 0.001f) volume.Value = v;
            GUILayout.Label(Mathf.RoundToInt(volume.Value * 100f) + "%");
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            for (int i = 0; i < Slots; i++)
            {
                GUILayout.BeginHorizontal();
                bool has = clips[i] != null;
                string label = has ? names[i].Value : (string.IsNullOrEmpty(files[i].Value) ? "(empty)" : "(loading...)");
                if (label.Length > 24) label = label.Substring(0, 22) + "...";
                GUILayout.Label((i + 1) + ". " + label, GUILayout.Width(210));
                GUI.enabled = has;
                if (GUILayout.Button("Play", GUILayout.Width(55))) Play(i);
                GUI.enabled = true;
                string keyText = waitingForKey == i ? "Press a key..." : "Key: " + KeyLabel(keys[i].Value);
                if (GUILayout.Button(keyText, GUILayout.Width(150))) waitingForKey = i;
                GUI.enabled = has || !string.IsNullOrEmpty(files[i].Value);
                if (GUILayout.Button("Remove", GUILayout.Width(70))) Remove(i);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUI.enabled = !picking && FreeSlot() >= 0;
            if (GUILayout.Button(picking ? "Choose a file..." : "Add Sound", GUILayout.Height(32), GUILayout.Width(160))) AddSound();
            GUI.enabled = true;
            if (GUILayout.Button("Stop all sounds", GUILayout.Height(32), GUILayout.Width(140))) player.Stop();
            if (GUILayout.Button("Close", GUILayout.Height(32), GUILayout.Width(80))) open = false;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            bool hear = GUILayout.Toggle(hearFriends.Value, " Hear sounds that friends in my online lobby play");
            if (hear != hearFriends.Value) hearFriends.Value = hear;
            if (AbilityRegistry.AbilitiesSetting != null)
            {
                bool on = GUILayout.Toggle(AbilityRegistry.AbilitiesSetting.Value, " Modded abilities (the 7 new abilities)");
                if (on != AbilityRegistry.AbilitiesSetting.Value) AbilityRegistry.AbilitiesSetting.Value = on;
                if (on != AbilityRegistry.AbilitiesOn) GUILayout.Label("Restart the game for this to take effect.", red);
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Open/close the soundboard:", GUILayout.Width(200));
            string ok = waitingForKey == -1 ? "Press a key..." : KeyLabel(openKey.Value);
            if (GUILayout.Button(ok, GUILayout.Width(150))) waitingForKey = -1;
            GUILayout.EndHorizontal();
            if (waitingForKey != -2) GUILayout.Label("Press the key or controller button to use. Esc = no key.");

            if (!string.IsNullOrEmpty(message) && Time.unscaledTime < messageUntil)
                GUILayout.Label(message, messageIsError ? red : green);

            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private static bool InMenus()
        {
            try { return GameSession.inMenus; } catch { return true; }
        }

        // ------------------------------------------------------------ Windows file picker

        private volatile bool picking, pickerDone;
        private string pickedPath;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string lpstrFilter;
            public string lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public string lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir;
            public string lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public string lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        private void StartPicker()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor)
            {
                Say("The file picker only works on Windows. You can put MP3s in " + SoundFolder + " instead.", true);
                return;
            }
            IntPtr owner = IntPtr.Zero;
            try { owner = GetActiveWindow(); } catch { }
            picking = true;
            // The picker runs on its own thread, so the game (and online matches) keep running while it's open.
            var t = new Thread(() =>
            {
                string result = null;
                IntPtr buffer = IntPtr.Zero;
                try
                {
                    const int max = 4096;
                    buffer = Marshal.AllocHGlobal(max * 2);
                    Marshal.Copy(new byte[max * 2], 0, buffer, max * 2);
                    var ofn = new OpenFileName
                    {
                        lStructSize = Marshal.SizeOf(typeof(OpenFileName)),
                        hwndOwner = owner,
                        lpstrFilter = "MP3 sounds (*.mp3)\0*.mp3\0All files (*.*)\0*.*\0\0",
                        nFilterIndex = 1,
                        lpstrFile = buffer,
                        nMaxFile = max,
                        lpstrTitle = "Add a sound to the soundboard",
                        // OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR
                        Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008,
                    };
                    if (GetOpenFileNameW(ref ofn)) result = Marshal.PtrToStringUni(buffer);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Soundboard: the file picker failed: " + e.Message);
                }
                finally
                {
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                }
                pickedPath = result;
                pickerDone = true;
            });
            try { t.SetApartmentState(ApartmentState.STA); } catch { }
            t.IsBackground = true;
            t.Start();
        }
    }
}

namespace BoplExtraAbilities
{
    /// <summary>Starts the soundboard once the game's menus are up (like the colour picker).</summary>
    [HarmonyLib.HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Start))]
    internal static class Soundboard_MainMenu_Patch
    {
        [HarmonyLib.HarmonyPostfix]
        private static void Postfix() => Soundboard.SafeEnsure();
    }

    [HarmonyLib.HarmonyPatch(typeof(CharacterSelectHandler), nameof(CharacterSelectHandler.Start))]
    internal static class Soundboard_CharacterSelect_Patch
    {
        [HarmonyLib.HarmonyPostfix]
        private static void Postfix() => Soundboard.SafeEnsure();
    }

    [HarmonyLib.HarmonyPatch(typeof(SelectColor), nameof(SelectColor.Awake))]
    internal static class Soundboard_SelectColor_Patch
    {
        [HarmonyLib.HarmonyPostfix]
        private static void Postfix() => Soundboard.SafeEnsure();
    }
}
