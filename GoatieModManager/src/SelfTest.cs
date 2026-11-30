using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace HornsModManager
{
    // "Goatie Mod Manager.exe --selftest [outfile]" runs every operation against a fake game folder in %TEMP%
    // and reports where the real game was detected. It never touches the real game folder.
    static class SelfTest
    {
        static readonly StringBuilder log = new StringBuilder();
        static int fails;

        public static int Run(string outFile)
        {
            string root = Path.Combine(Path.GetTempPath(), "hhmm-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try { Tests(root); }
            catch (Exception e) { Fail("crashed: " + e); }
            finally { try { Directory.Delete(root, true); } catch { } }

            Line(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
            string text = log.ToString();
            try { Console.Write(text); } catch { }
            File.WriteAllText(outFile ?? Path.Combine(Path.GetTempPath(), "hhmm-selftest.txt"), text);
            return fails == 0 ? 0 : 1;
        }

        static void Tests(string root)
        {
            string real = GameLocator.Find();
            Line("Detected real game: " + (real ?? "(not found)"));
            if (real != null) Line("Real game set up for modding: " + new Modding(real).IsSetUp);
            Line("Steam libraries: " + string.Join(" | ", GameLocator.SteamLibraries()));

            string game = Path.Combine(root, "HIGH HORNS");
            Directory.CreateDirectory(Path.Combine(game, "HIGH HORNS_Data"));
            File.WriteAllText(Path.Combine(game, "HIGH HORNS.exe"), "");
            Check("fake folder counts as the game", GameLocator.IsGameFolder(game));
            Check("random folder does not", !GameLocator.IsGameFolder(root));

            var m = new Modding(game);
            Check("starts not set up", !m.IsSetUp && !m.IsPartial);
            m.SetUp();
            Check("set up after SetUp", m.IsSetUp);
            Check("plugins folder made", Directory.Exists(m.PluginsDir));
            Check("Goatie Core installed by setup", m.CoreInstalled && !m.CoreNeedsUpdate);
            Check("bundled Goatie Core is v1.1.0", Modding.BundledCoreVersion == new Version(1, 1, 0, 0));
            Check("GoatieMarkers installed next to it", File.Exists(Path.Combine(m.PluginsDir, Modding.CoreFolder, "GoatieMarkers.dll")));
            Line("Bundled Goatie Core: " + Modding.BundledCoreVersion);
            Check("core dlls extracted", File.Exists(Path.Combine(m.BepInExDir, "core", "BepInEx.dll")) && File.Exists(Path.Combine(m.BepInExDir, "core", "0Harmony.dll")));

            File.WriteAllText(Path.Combine(game, "doorstop_config.ini"), "custom");
            m.SetUp();
            Check("re-setup keeps the doorstop config", File.ReadAllText(Path.Combine(game, "doorstop_config.ini")) == "custom");

            // A real dll to install.
            string src = Path.Combine(root, "src");
            Directory.CreateDirectory(src);
            byte[] dllBytes = File.ReadAllBytes(Path.Combine(m.BepInExDir, "core", "MonoMod.Utils.dll"));
            string loose = Path.Combine(src, "LooseMod.dll");
            File.WriteAllBytes(loose, dllBytes);
            Check("add dll", m.AddMod(loose) == "LooseMod.dll" && File.Exists(Path.Combine(m.PluginsDir, "LooseMod.dll")));

            string thunder = Zip(src, "ThunderMod.zip", ("manifest.json", null), ("icon.png", null), ("plugins/Thunder.dll", dllBytes), ("config/thunder.cfg", null));
            m.AddMod(thunder);
            Check("thunderstore zip -> plugins/ThunderMod/Thunder.dll", File.Exists(Path.Combine(m.PluginsDir, "ThunderMod", "Thunder.dll")));
            Check("thunderstore zip config copied", File.Exists(Path.Combine(m.BepInExDir, "config", "thunder.cfg")));
            Check("manifest not copied into the game", !File.Exists(Path.Combine(game, "manifest.json")) && !File.Exists(Path.Combine(m.PluginsDir, "manifest.json")));

            string bep = Zip(src, "BepPack.zip", ("BepInEx/plugins/Pack/Pack.dll", dllBytes), ("BepInEx/plugins/Pack/data.txt", null), ("README.md", null));
            m.AddMod(bep);
            Check("BepInEx-layout zip -> plugins/Pack", File.Exists(Path.Combine(m.PluginsDir, "Pack", "Pack.dll")) && File.Exists(Path.Combine(m.PluginsDir, "Pack", "data.txt")));

            string folder = Zip(src, "whatever-v2.zip", ("FolderMod/FolderMod.dll", dllBytes), ("FolderMod/assets/thing.png", null));
            m.AddMod(folder);
            Check("single-folder zip unwraps to plugins/FolderMod", File.Exists(Path.Combine(m.PluginsDir, "FolderMod", "FolderMod.dll")) && File.Exists(Path.Combine(m.PluginsDir, "FolderMod", "assets", "thing.png")));

            string flat = Zip(src, "FlatMod.zip", ("Flat.dll", dllBytes), ("Flat.txt", null));
            m.AddMod(flat);
            Check("flat zip -> plugins/FlatMod", File.Exists(Path.Combine(m.PluginsDir, "FlatMod", "Flat.dll")));

            Check("zip with no dll refused", Throws(() => m.AddMod(Zip(src, "NoDll.zip", ("readme.txt", null)))));
            Check("zip slip refused", Throws(() => m.AddMod(Zip(src, "Evil.zip", ("../../evil.dll", dllBytes)))) && !File.Exists(Path.Combine(root, "evil.dll")));
            Check("other file types refused", Throws(() => m.AddMod(Path.Combine(game, "HIGH HORNS.exe"))));

            var mods = m.ListMods();
            Line("Mods: " + string.Join(", ", mods.Select(x => x.Name + (x.Enabled ? "" : " (off)") + (x.Version.Length > 0 ? " v" + x.Version : ""))));
            Check("lists 5 mods + Goatie Core", mods.Count == 6);

            var thunderEntry = mods.First(x => x.Name == "ThunderMod");
            m.SetEnabled(thunderEntry, false);
            Check("disable moves to plugins_disabled", Directory.Exists(Path.Combine(m.DisabledDir, "ThunderMod")) && !Directory.Exists(Path.Combine(m.PluginsDir, "ThunderMod")));
            Check("disabled shows as off", m.ListMods().First(x => x.Name == "ThunderMod").Enabled == false);
            m.SetEnabled(thunderEntry, true);
            Check("enable moves it back", Directory.Exists(Path.Combine(m.PluginsDir, "ThunderMod")));

            var looseEntry = m.ListMods().First(x => x.Name == "LooseMod.dll");
            m.SetEnabled(looseEntry, false);
            m.AddMod(loose);
            Check("re-adding a disabled dll replaces the disabled copy", File.Exists(Path.Combine(m.PluginsDir, "LooseMod.dll")) && !File.Exists(Path.Combine(m.DisabledDir, "LooseMod.dll")));

            m.Remove(m.ListMods().First(x => x.Name == "FlatMod"), recycle: false);
            m.Remove(m.ListMods().First(x => x.Name == "LooseMod.dll"), recycle: false);
            Check("remove folder + dll", m.ListMods().Count == 4);

            var core = m.ListMods().First(x => x.Name == Modding.CoreFolder);
            m.SetEnabled(core, false);
            Check("turning Goatie Core off sticks (not reinstalled)", m.CoreDisabled && !m.CoreNeedsUpdate);
            m.InstallCore();
            Check("...even when setup runs again", !m.CoreInstalled);
            m.SetEnabled(m.ListMods().First(x => x.Name == Modding.CoreFolder), true);
            File.WriteAllBytes(m.CoreDll, new byte[] { 1, 2, 3 });
            Check("broken Goatie Core gets replaced", m.CoreNeedsUpdate);
            m.InstallCore();
            Check("Goatie Core repaired", !m.CoreNeedsUpdate);

            string obj = Path.Combine(src, "thing.obj");
            File.WriteAllText(obj, "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nf 1/1 2/2 3/3 4/4\n");
            string png = Path.Combine(src, "thing.png");
            using (var bmp = new System.Drawing.Bitmap(8, 8)) bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            var info = new SpawnableInfo { name = "Test Thing!", author = "me", url = "https://github.com/me/things/releases/download/v1/test_thing.goatie", mass = 2f };
            string packA = Path.Combine(src, "a.goatie"), packB = Path.Combine(src, "b.goatie");
            string h1 = SpawnablePacks.Build(info, obj, png, packA);
            System.Threading.Thread.Sleep(1100);
            string h2 = SpawnablePacks.Build(info, obj, png, packB);
            Check("pack id made from name", info.id == "test_thing");
            Check("same inputs give the same hash (re-uploads stay valid)", h1 == h2 && h1.Length == 16);
            var read = SpawnablePacks.Read(packA);
            Check("pack reads back", read.Info.name == "Test Thing!" && read.Info.mass == 2f && read.Triangles == 2 && read.Hash == h1);
            Check("http link refused", SpawnablePacks.CheckUrl("http://github.com/x.goatie") != null);
            Check("unknown host refused", SpawnablePacks.CheckUrl("https://evil.example.com/x.goatie") != null);
            Check("github link ok, empty link ok", SpawnablePacks.CheckUrl(info.url) == null && SpawnablePacks.CheckUrl("") == null);
            var bad = new SpawnableInfo { name = "Bad", url = "https://evil.example.com/x" };
            Check("build refuses a bad link", Throws(() => SpawnablePacks.Build(bad, obj, png, Path.Combine(src, "bad.goatie"))));
            string big = Path.Combine(src, "big.obj");
            File.WriteAllText(big, "v 0 0 0\nv 1 0 0\nv 1 1 0\n" + string.Concat(Enumerable.Repeat("f 1 2 3\n", SpawnablePacks.MaxTris + 1)));
            Check("too many triangles refused", Throws(() => SpawnablePacks.Build(new SpawnableInfo { name = "Big" }, big, null, Path.Combine(src, "big.goatie"))));
            Check("not-a-pack refused", Throws(() => SpawnablePacks.Read(Zip(src, "fake.goatie", ("readme.txt", null)))));

            Check("add spawnable", m.AddSpawnable(packA) == "Test Thing!" && File.Exists(Path.Combine(m.SpawnablesDir, "test_thing.goatie")));
            info.version = "2.0.0";
            SpawnablePacks.Build(info, obj, png, packB);
            m.AddSpawnable(packB);
            var sp = m.ListSpawnables();
            Check("re-adding the same id replaces the old version", sp.Count == 1 && sp[0].Info.version == "2.0.0");
            m.RemoveSpawnable(sp[0], recycle: false);
            Check("remove spawnable", m.ListSpawnables().Count == 0);

            string conePack = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "sdk", "cone_buddy.goatie");
            string coneObj = Path.Combine(src, "cone.obj"), conePng = Path.Combine(src, "cone.png");
            if (File.Exists(conePack))
                using (var cz = ZipFile.OpenRead(conePack))
                {
                    cz.GetEntry("model.obj").ExtractToFile(coneObj, true);
                    cz.GetEntry("texture.png").ExtractToFile(conePng, true);
                }
            if (File.Exists(coneObj))
            {
                string cone = Path.Combine(src, "cone.goatie");
                SpawnablePacks.Build(new SpawnableInfo { name = "Cone Buddy", author = "test", scale = 3f, mass = 1.5f }, coneObj, conePng, cone);
                var c = SpawnablePacks.Read(cone);
                Line($"Cone Buddy pack: {new FileInfo(cone).Length / 1024} KB, {c.Triangles} triangles, hash {c.Hash}");
                Check("real model (Cone Buddy) packs fine", c.Triangles > 1000);
            }

            // Optional: point GOATIE_TEST_MOUNTAIN at a mountain .goatie built with the SDK.
            string example = Environment.GetEnvironmentVariable("GOATIE_TEST_MOUNTAIN") ?? "";
            if (File.Exists(example))
            {
                var mt = MountainPacks.Read(example);
                Line($"Spire mountain: {mt.Name}, replaces {mt.SlotName}, Unity {mt.Info.unity}, {mt.Size / 1024} KB");
                Check("Spire mountain reads", mt.Info.id == "my_spire" && mt.Info.slot == "Forest");
                Check("add mountain", m.AddMountain(example) == "My Spire" && m.ListMountains().Count == 1);
                Check("a mountain isn't taken as a spawnable", Throws(() => SpawnablePacks.Read(example)));
                m.RemoveMountain(m.ListMountains()[0], recycle: false);
                Check("remove mountain", m.ListMountains().Count == 0);
            }
            else Line("(no Spire mountain built yet, skipping mountain checks)");
            Check("a spawnable isn't taken as a mountain", Throws(() => MountainPacks.Read(packA)));

            m.RemoveLoader();
            Check("turn off: not set up", !m.IsSetUp);
            Check("turn off: counts as partial (repairable)", m.IsPartial);
            Check("turn off keeps mods", Directory.Exists(Path.Combine(m.PluginsDir, "Pack")));
            m.SetUp();
            Check("set up again brings it back with mods", m.IsSetUp && m.ListMods().Count == 4);
        }

        static string Zip(string dir, string name, params (string path, byte[] data)[] files)
        {
            string p = Path.Combine(dir, name);
            using (var z = ZipFile.Open(p, ZipArchiveMode.Create))
                foreach (var (path, data) in files)
                    using (var s = z.CreateEntry(path).Open())
                    {
                        var b = data ?? Encoding.UTF8.GetBytes("x");
                        s.Write(b, 0, b.Length);
                    }
            return p;
        }

        static bool Throws(Action a)
        {
            try { a(); return false; }
            catch { return true; }
        }

        static void Check(string what, bool ok)
        {
            if (!ok) fails++;
            Line((ok ? "PASS " : "FAIL ") + what);
        }

        static void Fail(string s) { fails++; Line("FAIL " + s); }
        static void Line(string s) => log.AppendLine(s);
    }
}
