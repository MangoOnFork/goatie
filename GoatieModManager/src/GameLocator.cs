using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HornsModManager
{
    // Finds the HIGH HORNS install through Steam: SteamPath -> libraryfolders.vdf -> appmanifest_4570030.acf.
    public static class GameLocator
    {
        public const string AppId = "4570030";
        public const string ExeName = "HIGH HORNS.exe";

        public static bool IsGameFolder(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, ExeName)) && Directory.Exists(Path.Combine(dir, "HIGH HORNS_Data"));

        public static string Find()
        {
            foreach (var lib in SteamLibraries())
            {
                try
                {
                    string apps = Path.Combine(lib, "steamapps");
                    string manifest = Path.Combine(apps, "appmanifest_" + AppId + ".acf");
                    string installDir = "HIGH HORNS";
                    if (File.Exists(manifest))
                    {
                        var m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                        if (m.Success) installDir = m.Groups[1].Value;
                    }
                    string dir = Path.Combine(apps, "common", installDir);
                    if (IsGameFolder(dir)) return RealCase(Path.GetFullPath(dir));
                }
                catch { /* unreadable library, try the next */ }
            }
            return null;
        }

        public static List<string> SteamLibraries()
        {
            var libs = new List<string>();
            void Add(string p)
            {
                if (string.IsNullOrWhiteSpace(p)) return;
                try
                {
                    p = Path.GetFullPath(p.Replace('/', '\\'));
                    if (Directory.Exists(p) && !libs.Exists(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) libs.Add(p);
                }
                catch { }
            }

            var roots = new List<string>
            {
                Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                Reg(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
                @"C:\Program Files (x86)\Steam",
                @"C:\Program Files\Steam",
            };
            foreach (var root in roots)
            {
                Add(root);
                if (string.IsNullOrEmpty(root)) continue;
                try
                {
                    string vdf = Path.Combine(root.Replace('/', '\\'), "steamapps", "libraryfolders.vdf");
                    if (!File.Exists(vdf)) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase))
                        Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                }
                catch { }
            }
            // Common second-drive library spots, in case Steam's files are missing.
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    Add(Path.Combine(d.RootDirectory.FullName, "SteamLibrary"));
                    Add(Path.Combine(d.RootDirectory.FullName, "Steam"));
                }
                catch { }
            }
            return libs;
        }

        // Steam stores paths lowercased ("c:/program files (x86)/steam"). Rebuild the path with the folders' real names.
        public static string RealCase(string path)
        {
            try
            {
                var di = new DirectoryInfo(path);
                if (di.Parent == null) return di.FullName.ToUpperInvariant();
                string parent = RealCase(di.Parent.FullName);
                var match = new DirectoryInfo(parent).GetDirectories(di.Name);
                return Path.Combine(parent, match.Length > 0 ? match[0].Name : di.Name);
            }
            catch { return path; }
        }

        static string Reg(RegistryKey hive, string path, string name)
        {
            try
            {
                using (var k = hive.OpenSubKey(path)) return k?.GetValue(name) as string;
            }
            catch { return null; }
        }
    }
}
