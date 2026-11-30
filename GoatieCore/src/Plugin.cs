using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace GoatieCore
{
    [BepInPlugin(Guid, "Goatie Core", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "goatie.core";
        public const string Version = "1.1.0";

        internal static Plugin I;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> AutoDownload, ModTablet;
        internal static ConfigEntry<string> DownloadHosts;

        void Awake()
        {
            I = this;
            Log = Logger;
            ModTablet = Config.Bind("Tablet", "ModTab", true, "Show the MOD tab on your tablet (custom spawnables and anything mods add).");
            AutoDownload = Config.Bind("Spawnables", "AutoDownload", true, "Download custom spawnables other players spawn (allowed hosts only, data only, hash checked).");
            DownloadHosts = Config.Bind("Spawnables", "AllowedHosts",
                "github.com,raw.githubusercontent.com,objects.githubusercontent.com,release-assets.githubusercontent.com,gist.githubusercontent.com,thunderstore.io,gcdn.thunderstore.io,files.catbox.moe",
                "Hosts custom spawnables may be downloaded from (https only, comma separated).");
            Directory.CreateDirectory(Spawnables.InstalledDir);
            Directory.CreateDirectory(Mountains.Dir);
            // Load the marker components now so mountain bundles find their scripts.
            Log.LogInfo("Mountain components: " + typeof(GoatieMarkers.GoatieMountain).Assembly.GetName().Version);
            Mountains.Init();
            new Harmony(Guid).PatchAll();
            Log.LogInfo($"Goatie Core {Version} loaded. GGM tab is on the spawn TV.");
        }
    }
}
