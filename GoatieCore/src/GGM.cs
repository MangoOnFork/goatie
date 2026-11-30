using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace GoatieCore
{
    /// <summary>API for other mods. See GGM for modders.md.</summary>
    public static class GGM
    {
        public enum Kind { Header, Text, Toggle, Slider, Choice, Button }

        /// <summary>One row on the GGM Settings page.</summary>
        public sealed class Setting
        {
            public string Mod;
            public string Label;
            public Kind Kind;
            public Func<bool> GetBool;
            public Action<bool> SetBool;
            public Func<float> GetFloat;
            public Action<float> SetFloat;
            public float Min, Max;
            public bool Whole;
            public string Format = "0.##";
            public string[] Options;
            public Func<int> GetIndex;
            public Action<int> SetIndex;
            public Action Click;
            public Func<string> GetText;
        }

        /// <summary>A tile on the tablet's MOD tab.</summary>
        public sealed class TabletButton
        {
            public string Mod;
            public string Label;
            public Func<string> Click; // returns a short message to show on the tablet, or null
        }

        static readonly List<Setting> custom = new List<Setting>();
        static readonly HashSet<string> hiddenConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Plugin.Guid };
        static readonly List<TabletButton> tabletButtons = new List<TabletButton>();

        public static void AddToggle(string mod, string label, Func<bool> get, Action<bool> set) =>
            custom.Add(new Setting { Mod = mod, Label = label, Kind = Kind.Toggle, GetBool = get, SetBool = set });

        public static void AddSlider(string mod, string label, float min, float max, Func<float> get, Action<float> set, bool wholeNumbers = false, string format = "0.##") =>
            custom.Add(new Setting { Mod = mod, Label = label, Kind = Kind.Slider, Min = min, Max = max, GetFloat = get, SetFloat = set, Whole = wholeNumbers, Format = format });

        public static void AddChoice(string mod, string label, string[] options, Func<int> get, Action<int> set) =>
            custom.Add(new Setting { Mod = mod, Label = label, Kind = Kind.Choice, Options = options, GetIndex = get, SetIndex = set });

        public static void AddButton(string mod, string label, Action click) =>
            custom.Add(new Setting { Mod = mod, Label = label, Kind = Kind.Button, Click = click });

        /// <summary>A line of text that is re-read every time the page is shown (status, counts, versions).</summary>
        public static void AddText(string mod, Func<string> text) =>
            custom.Add(new Setting { Mod = mod, Kind = Kind.Text, GetText = text });

        /// <summary>Stops a plugin's BepInEx config from being listed automatically (use when you add your own rows).</summary>
        public static void HideConfig(string pluginGuid) => hiddenConfigs.Add(pluginGuid);

        /// <summary>A tile on the tablet's MOD tab. click returns a short message to show, or null.</summary>
        public static void AddTabletButton(string mod, string label, Func<string> click) =>
            tabletButtons.Add(new TabletButton { Mod = mod, Label = label, Click = click });

        /// <summary>Whether GGM downloads custom spawnables other players spawn.</summary>
        public static bool AutoDownload { get => Plugin.AutoDownload.Value; set => Plugin.AutoDownload.Value = value; }

        /// <summary>Modded matchmaking (Quick Join / browser / new lobbies are modded). Same switch as GGM > Lobbies on the TV.</summary>
        public static bool ModdedMatchmaking { get => Lobbies.ModdedMode; set => Lobbies.SetModdedMode(value); }

        /// <summary>True when the lobby you're in was made by a modded player (so the others run mods too).</summary>
        public static bool InModdedLobby => Lobbies.InModdedLobby;

        /// <summary>Fired when modded matchmaking is switched on or off from the TV.</summary>
        public static event Action ModdedModeChanged { add => Lobbies.Changed += value; remove => Lobbies.Changed -= value; }

        /// <summary>Shows a short message on the GGM TV tab and the tablet's MOD tab.</summary>
        public static void Message(string text)
        {
            Tv.Toast(text);
            TabletMod.Toast(text);
        }

        internal static IReadOnlyList<TabletButton> TabletButtons => tabletButtons;

        internal static List<Setting> AllSettings()
        {
            var rows = new List<Setting>();
            const string G = "Goatie Core";
            rows.Add(new Setting { Mod = G, Label = "GGM", Kind = Kind.Header });
            rows.Add(new Setting { Mod = G, Label = "MOD tab on my tablet", Kind = Kind.Toggle, GetBool = () => Plugin.ModTablet.Value, SetBool = v => { Plugin.ModTablet.Value = v; TabletMod.Refresh(); } });
            rows.Add(new Setting { Mod = G, Label = "Auto-download spawnables", Kind = Kind.Toggle, GetBool = () => Plugin.AutoDownload.Value, SetBool = v => Plugin.AutoDownload.Value = v });
            rows.Add(new Setting { Mod = G, Label = "Reload spawnable packs", Kind = Kind.Button, Click = () => Tv.Toast(Spawnables.Reload()) });
            rows.Add(new Setting { Mod = G, Label = "Clear downloaded packs", Kind = Kind.Button, Click = () => { Spawnables.ClearCache(); Tv.Toast("Downloaded packs cleared"); } });

            // Mods: custom rows first, then their config entries.
            var plugins = Chainloader.PluginInfos.Values.Where(p => p?.Instance != null && p.Metadata.GUID != Plugin.Guid)
                                     .OrderBy(p => p.Metadata.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var names = plugins.Select(p => p.Metadata.Name).Concat(custom.Select(c => c.Mod)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string mod in names)
            {
                var mine = custom.Where(c => string.Equals(c.Mod, mod, StringComparison.OrdinalIgnoreCase)).ToList();
                var plugin = plugins.FirstOrDefault(p => string.Equals(p.Metadata.Name, mod, StringComparison.OrdinalIgnoreCase));
                var auto = plugin != null && !hiddenConfigs.Contains(plugin.Metadata.GUID) ? FromConfig(mod, plugin.Instance.Config) : new List<Setting>();
                if (mine.Count + auto.Count == 0) continue;
                rows.Add(new Setting { Mod = mod, Label = mod, Kind = Kind.Header });
                rows.AddRange(mine);
                rows.AddRange(auto);
            }
            return rows;
        }

        static List<Setting> FromConfig(string mod, ConfigFile cfg)
        {
            var list = new List<Setting>();
            foreach (var e in ((System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<ConfigDefinition, ConfigEntryBase>>)cfg).Select(kv => kv.Value))
            {
                var s = FromEntry(mod, e);
                if (s != null) list.Add(s);
            }
            return list;
        }

        static Setting FromEntry(string mod, ConfigEntryBase e)
        {
            string label = Pretty(e.Definition.Key);
            var t = e.SettingType;
            var acc = e.Description?.AcceptableValues;
            if (t == typeof(bool))
                return new Setting { Mod = mod, Label = label, Kind = Kind.Toggle, GetBool = () => (bool)e.BoxedValue, SetBool = v => e.BoxedValue = v };

            if ((t == typeof(float) || t == typeof(int) || t == typeof(double)) && acc != null && acc.GetType().Name.StartsWith("AcceptableValueRange"))
            {
                float min = Convert.ToSingle(acc.GetType().GetProperty("MinValue").GetValue(acc));
                float max = Convert.ToSingle(acc.GetType().GetProperty("MaxValue").GetValue(acc));
                return new Setting
                {
                    Mod = mod, Label = label, Kind = Kind.Slider, Min = min, Max = max, Whole = t == typeof(int),
                    GetFloat = () => Convert.ToSingle(e.BoxedValue),
                    SetFloat = v => e.BoxedValue = Convert.ChangeType(t == typeof(int) ? Math.Round(v) : v, t),
                };
            }

            string[] options = null;
            if (t.IsEnum) options = Enum.GetNames(t);
            else if (acc != null && acc.GetType().Name.StartsWith("AcceptableValueList"))
            {
                var values = (Array)acc.GetType().GetProperty("AcceptableValues").GetValue(acc);
                options = values.Cast<object>().Select(o => o.ToString()).ToArray();
            }
            if (options != null && options.Length > 0)
            {
                var opts = options;
                return new Setting
                {
                    Mod = mod, Label = label, Kind = Kind.Choice, Options = opts,
                    GetIndex = () => Math.Max(0, Array.IndexOf(opts, e.BoxedValue?.ToString())),
                    SetIndex = i => e.BoxedValue = t.IsEnum ? Enum.Parse(t, opts[i]) : Convert.ChangeType(opts[i], t),
                };
            }
            return null; // free text, unranged numbers, key binds: not editable on the TV
        }

        // "SprintMultiplier" -> "Sprint Multiplier", "NoProgressWhileModding" -> "No Progress While Modding"
        static string Pretty(string key)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == '_') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && (char.IsLower(key[i - 1]) || (i + 1 < key.Length && char.IsLower(key[i + 1]) && char.IsUpper(key[i - 1])))) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }
}
