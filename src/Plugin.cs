using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Entry point. BepInEx loads this when the game starts.
    /// It switches on all the Harmony patches in this mod; the patches do the rest
    /// (adding the abilities to the game's ability list, flipping gravity, etc.).
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.daboss404.boplextraabilities";
        public const string Name = "Bopl Extra Abilities";
        public const string Version = "1.6.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            // Switch on each patch separately, so one that doesn't fit this game version
            // can't stop all the others.
            var harmony = new Harmony(Guid);
            int ok = 0, bad = 0;
            foreach (System.Type t in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try
                {
                    var patched = harmony.CreateClassProcessor(t).Patch();
                    if (patched != null && patched.Count > 0) ok++;
                }
                catch (System.Exception e)
                {
                    bad++;
                    Log.LogError($"Patch '{t.Name}' failed (that part of the mod won't work): {e}");
                }
            }
            Log.LogInfo($"Patches switched on: {ok}, failed: {bad}.");
            Log.LogInfo($"{Name} {Version} loaded: 7 abilities, the colour picker and the soundboard (press F8).");

            // The game may already have created its ability list before we loaded.
            ListHookHelper.TryNow();

            try { Soundboard.Ensure(); }
            catch (System.Exception e) { Log.LogError("The soundboard couldn't start: " + e); }
        }
    }
}
