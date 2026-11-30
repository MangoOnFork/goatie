using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace HornsModManager
{
    public sealed class ModEntry
    {
        public string Name;        // display name (file or folder name)
        public string Path;        // full path on disk
        public bool IsFolder;
        public bool Enabled;
        public string Version;     // file version of the main dll, or ""
        public long Size;
    }

    public sealed class Modding
    {
        public Modding(string gameDir) { GameDir = gameDir; }

        public string GameDir { get; }
        public string BepInExDir => Path.Combine(GameDir, "BepInEx");
        public string PluginsDir => Path.Combine(BepInExDir, "plugins");
        public string DisabledDir => Path.Combine(BepInExDir, "plugins_disabled"); // outside plugins, so BepInEx skips it
        public string PatchersDir => Path.Combine(BepInExDir, "patchers");
        public string LogFile => Path.Combine(BepInExDir, "LogOutput.log");

        // The three files that make the game load BepInEx.
        static readonly string[] LoaderFiles = { "winhttp.dll", "doorstop_config.ini", ".doorstop_version" };

        public bool IsSetUp =>
            File.Exists(Path.Combine(GameDir, "winhttp.dll")) &&
            File.Exists(Path.Combine(GameDir, "doorstop_config.ini")) &&
            File.Exists(Path.Combine(BepInExDir, "core", "BepInEx.Preloader.dll"));

        // Half there: something BepInEx-ish exists but a piece is missing.
        public bool IsPartial => !IsSetUp && (Directory.Exists(Path.Combine(BepInExDir, "core")) || File.Exists(Path.Combine(GameDir, "winhttp.dll")));

        public static bool GameRunning() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameLocator.ExeName)).Length > 0;

        // Extracts the bundled BepInEx. Existing config files are kept; loader and core files are replaced.
        public void SetUp()
        {
            using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("bepinex.zip"))
            {
                if (res == null) throw new InvalidOperationException("The bundled BepInEx files are missing from this app.");
                using (var zip = new ZipArchive(res, ZipArchiveMode.Read))
                {
                    foreach (var e in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string dest = SafeCombine(GameDir, e.FullName);
                        if (e.FullName == "doorstop_config.ini" && File.Exists(dest)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        e.ExtractToFile(dest, true);
                    }
                }
            }
            Directory.CreateDirectory(PluginsDir);
            Directory.CreateDirectory(PatchersDir);
            Directory.CreateDirectory(Path.Combine(BepInExDir, "config"));
            InstallCore();
        }

        public const string CoreFolder = "GoatieCore";
        public string CoreDll => Path.Combine(PluginsDir, CoreFolder, "GoatieCore.dll");
        public string CoreDisabledDll => Path.Combine(DisabledDir, CoreFolder, "GoatieCore.dll");

        // GoatieMarkers.dll holds the mountain components; it has to sit next to Goatie Core.
        static readonly string[] CoreFiles = { "GoatieCore.dll", "GoatieMarkers.dll" };

        static byte[] Bundled(string name)
        {
            using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var ms = new MemoryStream())
            {
                if (res == null) throw new InvalidOperationException(name + " is missing from this app.");
                res.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static Version BundledCoreVersion
        {
            get
            {
                try { return Assembly.Load(Bundled("GoatieCore.dll")).GetName().Version; }
                catch { return new Version(0, 0); }
            }
        }

        public bool CoreInstalled => File.Exists(CoreDll);
        public bool CoreDisabled => !CoreInstalled && File.Exists(CoreDisabledDll);

        // True when GGM is missing (and not turned off on purpose) or any of its files differ from the ones in this app.
        public bool CoreNeedsUpdate
        {
            get
            {
                if (CoreDisabled) return false;
                foreach (var f in CoreFiles)
                {
                    string p = Path.Combine(PluginsDir, CoreFolder, f);
                    try { if (!File.Exists(p) || !File.ReadAllBytes(p).SequenceEqual(Bundled(f))) return true; }
                    catch { return true; }
                }
                return false;
            }
        }

        public void InstallCore()
        {
            if (CoreDisabled) return; // the player turned GGM off; leave it off
            Directory.CreateDirectory(Path.GetDirectoryName(CoreDll));
            foreach (var f in CoreFiles) File.WriteAllBytes(Path.Combine(PluginsDir, CoreFolder, f), Bundled(f));
        }

        // Removes only the loader, so the game runs unmodded. Mods, configs and BepInEx\core stay for next time.
        public void RemoveLoader()
        {
            foreach (var f in LoaderFiles)
            {
                string p = Path.Combine(GameDir, f);
                if (File.Exists(p)) File.Delete(p);
            }
        }

        public List<ModEntry> ListMods()
        {
            var list = new List<ModEntry>();
            Collect(PluginsDir, true, list);
            Collect(DisabledDir, false, list);
            return list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void Collect(string dir, bool enabled, List<ModEntry> list)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var dlls = Directory.GetFiles(d, "*.dll", SearchOption.AllDirectories);
                list.Add(new ModEntry
                {
                    Name = Path.GetFileName(d), Path = d, IsFolder = true, Enabled = enabled,
                    Version = dlls.Length > 0 ? FileVer(dlls.OrderByDescending(f => new FileInfo(f).Length).First()) : "",
                    Size = Directory.GetFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length),
                });
            }
            foreach (var f in Directory.GetFiles(dir, "*.dll"))
                list.Add(new ModEntry { Name = Path.GetFileName(f), Path = f, IsFolder = false, Enabled = enabled, Version = FileVer(f), Size = new FileInfo(f).Length });
        }

        static string FileVer(string f)
        {
            try { return FileVersionInfo.GetVersionInfo(f).FileVersion ?? ""; }
            catch { return ""; }
        }

        // Adds a .dll or a .zip. Returns a short description of what was installed.
        public string AddMod(string file)
        {
            Directory.CreateDirectory(PluginsDir);
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext == ".dll")
            {
                string dest = Path.Combine(PluginsDir, Path.GetFileName(file));
                RemoveDisabledCopy(Path.GetFileName(file));
                File.Copy(file, dest, true);
                return Path.GetFileName(file);
            }
            if (ext == ".zip") return AddZip(file);
            throw new InvalidOperationException("Mods must be a .dll or a .zip file.");
        }

        string AddZip(string file)
        {
            string modName = Path.GetFileNameWithoutExtension(file);
            using (var zip = ZipFile.OpenRead(file))
            {
                var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                if (!entries.Any(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("That zip has no .dll files in it, so it isn't a BepInEx mod.");

                string Norm(ZipArchiveEntry e) => e.FullName.Replace('\\', '/');
                bool hasBep = entries.Any(e => Norm(e).StartsWith("BepInEx/plugins/", StringComparison.OrdinalIgnoreCase) || Norm(e).StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase));
                bool hasPlug = entries.Any(e => Norm(e).StartsWith("plugins/", StringComparison.OrdinalIgnoreCase) || Norm(e).StartsWith("patchers/", StringComparison.OrdinalIgnoreCase));

                int n = 0;
                if (hasBep || hasPlug)
                {
                    foreach (var e in entries)
                    {
                        string p = Norm(e);
                        if (hasBep && p.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase)) p = p.Substring(8);
                        string sub = p.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase) ? "plugins"
                                   : p.StartsWith("patchers/", StringComparison.OrdinalIgnoreCase) ? "patchers"
                                   : p.StartsWith("config/", StringComparison.OrdinalIgnoreCase) ? "config" : null;
                        if (sub == null) continue; // manifest.json, icon.png, README etc.
                        string rest = p.Substring(sub.Length + 1);
                        if (rest.Length == 0) continue;
                        // Loose dlls in plugins/ get their own folder so Remove takes the whole mod.
                        if (sub == "plugins" && !rest.Contains('/')) rest = modName + "/" + rest;
                        string dest = SafeCombine(Path.Combine(BepInExDir, sub), rest);
                        if (sub == "config" && File.Exists(dest)) continue; // never overwrite someone's settings
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        e.ExtractToFile(dest, true);
                        n++;
                    }
                    return $"{modName} ({n} files)";
                }

                // Plain zip: unwrap a single top folder.
                var tops = entries.Select(e => Norm(e).Split('/')[0]).Distinct().ToList();
                bool singleFolder = tops.Count == 1 && entries.All(e => Norm(e).Contains('/'));
                string folderName = singleFolder ? tops[0] : modName;
                string target = SafeCombine(PluginsDir, folderName);
                RemoveDisabledCopy(folderName);
                foreach (var e in entries)
                {
                    string p = Norm(e);
                    if (singleFolder) p = p.Substring(tops[0].Length + 1);
                    string dest = SafeCombine(target, p);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    n++;
                }
                return $"{folderName} ({n} files)";
            }
        }

        void RemoveDisabledCopy(string name)
        {
            string p = Path.Combine(DisabledDir, name);
            if (File.Exists(p)) File.Delete(p);
            else if (Directory.Exists(p)) Directory.Delete(p, true);
        }

        // Moves a mod between plugins and plugins_disabled.
        public void SetEnabled(ModEntry m, bool enabled)
        {
            if (m.Enabled == enabled) return;
            string destDir = enabled ? PluginsDir : DisabledDir;
            Directory.CreateDirectory(destDir);
            string dest = Path.Combine(destDir, Path.GetFileName(m.Path));
            if (File.Exists(dest)) File.Delete(dest);
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            if (m.IsFolder) Directory.Move(m.Path, dest);
            else File.Move(m.Path, dest);
            m.Path = dest;
            m.Enabled = enabled;
        }

        // Sends a mod to the Recycle Bin, so a wrong click can be undone.
        public void Remove(ModEntry m, bool recycle = true)
        {
            var opt = recycle ? Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin : Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently;
            var ui = Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs;
            if (m.IsFolder) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(m.Path, ui, opt);
            else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(m.Path, ui, opt);
        }

        public string SpawnablesDir => Path.Combine(BepInExDir, "goatie", "spawnables");

        public List<PackEntry> ListSpawnables(List<string> broken = null)
        {
            var list = new List<PackEntry>();
            if (!Directory.Exists(SpawnablesDir)) return list;
            foreach (var f in Directory.GetFiles(SpawnablesDir, "*.goatie"))
            {
                try { list.Add(SpawnablePacks.Read(f)); }
                catch (Exception e) { broken?.Add(Path.GetFileName(f) + ": " + e.Message); }
            }
            return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Checks the pack, then copies it in as <id>.goatie (replacing an older version of the same spawnable).
        public string AddSpawnable(string file)
        {
            var pack = SpawnablePacks.Read(file);
            Directory.CreateDirectory(SpawnablesDir);
            foreach (var old in ListSpawnables().Where(p => p.Info.id == pack.Info.id)) File.Delete(old.Path);
            File.Copy(file, Path.Combine(SpawnablesDir, pack.Info.id + ".goatie"), true);
            return pack.Name;
        }

        public string MountainsDir => Path.Combine(BepInExDir, "goatie", "mountains");

        public List<MountainEntry> ListMountains(List<string> broken = null)
        {
            var list = new List<MountainEntry>();
            if (!Directory.Exists(MountainsDir)) return list;
            foreach (var f in Directory.GetFiles(MountainsDir, "*.goatie"))
            {
                try { list.Add(MountainPacks.Read(f)); }
                catch (Exception e) { broken?.Add(Path.GetFileName(f) + ": " + e.Message); }
            }
            return list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public string AddMountain(string file)
        {
            var m = MountainPacks.Read(file);
            Directory.CreateDirectory(MountainsDir);
            foreach (var old in ListMountains().Where(x => x.Info.id == m.Info.id)) File.Delete(old.Path);
            File.Copy(file, Path.Combine(MountainsDir, m.Info.id + ".goatie"), true);
            return m.Name;
        }

        public void RemoveMountain(MountainEntry m, bool recycle = true)
        {
            var opt = recycle ? Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin : Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(m.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, opt);
        }

        public void RemoveSpawnable(PackEntry p, bool recycle = true)
        {
            var opt = recycle ? Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin : Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, opt);
        }

        // Stops "../" in a zip from writing outside the target folder.
        static string SafeCombine(string root, string relative)
        {
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The zip tried to put a file outside the game folder: " + relative);
            return full;
        }
    }
}
