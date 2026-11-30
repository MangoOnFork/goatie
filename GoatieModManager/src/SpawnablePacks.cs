using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HornsModManager
{
    // .goatie spawnable packs: a zip with spawnable.json + model.obj (+ texture.png). Read by horns-mod in game.
    // Keep these rules in sync with horns-mod's Spawnables.cs (sizes, caps, json fields).
    public sealed class SpawnableInfo
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string author { get; set; } = "";
        public string version { get; set; } = "1.0.0";
        public string url { get; set; } = "";
        public float mass { get; set; } = 1f;
        public float scale { get; set; } = 1f;
        public string collider { get; set; } = "convex";
    }

    public sealed class PackEntry
    {
        public string Path;
        public SpawnableInfo Info;
        public string Hash;
        public int Triangles;
        public string Name => string.IsNullOrEmpty(Info.name) ? Info.id : Info.name;
    }

    public static class SpawnablePacks
    {
        public const long MaxPackBytes = 8L * 1024 * 1024;
        public const int MaxTris = 30000;
        public const int MaxTexture = 2048;
        public static readonly string[] Colliders = { "convex", "box", "sphere" };
        public static readonly string[] AllowedHosts =
        {
            "github.com", "raw.githubusercontent.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com",
            "gist.githubusercontent.com", "thunderstore.io", "gcdn.thunderstore.io", "files.catbox.moe",
        };

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static string HashOf(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }

        public static string MakeId(string name)
        {
            string id = Regex.Replace((name ?? "").Trim().ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
            return id.Length == 0 ? "spawnable" : id;
        }

        // Why a download link won't auto-download in game, or null if it's fine. Empty is allowed (installed-only).
        public static string CheckUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return "The link must start with https://";
            if (!AllowedHosts.Any(h => string.Equals(h, u.Host, StringComparison.OrdinalIgnoreCase)))
                return u.Host + " isn't an allowed host. Use GitHub, Thunderstore or catbox.moe:\n" + string.Join(", ", AllowedHosts);
            return null;
        }

        public static int CountTriangles(IEnumerable<string> objLines)
        {
            int tris = 0;
            foreach (var raw in objLines)
            {
                var l = raw.TrimStart();
                if (!l.StartsWith("f ")) continue;
                int verts = l.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length - 1;
                if (verts >= 3) tris += verts - 2;
            }
            return tris;
        }

        // Builds a .goatie from an OBJ and optional PNG. Returns the new pack's hash.
        public static string Build(SpawnableInfo info, string objPath, string pngPath, string outPath)
        {
            if (string.IsNullOrWhiteSpace(info.name)) throw new InvalidOperationException("Give it a name.");
            info.id = MakeId(string.IsNullOrWhiteSpace(info.id) ? info.name : info.id);
            info.url = (info.url ?? "").Trim();
            string urlProblem = CheckUrl(info.url);
            if (urlProblem != null) throw new InvalidOperationException(urlProblem);
            if (!Colliders.Contains(info.collider)) info.collider = "convex";
            if (info.mass <= 0 || info.mass > 50) throw new InvalidOperationException("Mass must be between 0.05 and 50 kg.");
            if (info.scale <= 0 || info.scale > 20) throw new InvalidOperationException("Scale must be between 0.01 and 20.");

            if (!File.Exists(objPath)) throw new InvalidOperationException("Pick a .obj model.");
            var objLines = File.ReadAllLines(objPath);
            int tris = CountTriangles(objLines);
            if (tris == 0) throw new InvalidOperationException("That .obj has no faces.");
            if (tris > MaxTris) throw new InvalidOperationException($"Too many triangles ({tris}, max {MaxTris}).");
            if (!string.IsNullOrEmpty(pngPath))
            {
                if (!File.Exists(pngPath)) throw new InvalidOperationException("The texture file is missing.");
                using (var img = Image.FromFile(pngPath))
                    if (img.Width > MaxTexture || img.Height > MaxTexture)
                        throw new InvalidOperationException($"Texture too big ({img.Width}x{img.Height}, max {MaxTexture}).");
            }

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    // Fixed timestamps so the same inputs always give the same file (and the same hash).
                    Add(zip, "spawnable.json", Encoding.UTF8.GetBytes(Json.Serialize(info)));
                    Add(zip, "model.obj", File.ReadAllBytes(objPath));
                    if (!string.IsNullOrEmpty(pngPath)) Add(zip, "texture.png", File.ReadAllBytes(pngPath));
                }
                bytes = ms.ToArray();
            }
            if (bytes.Length > MaxPackBytes) throw new InvalidOperationException("The pack is bigger than 8 MB. Use a smaller texture or model.");
            File.WriteAllBytes(outPath, bytes);
            return HashOf(bytes);
        }

        static void Add(ZipArchive zip, string name, byte[] data)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using (var s = e.Open()) s.Write(data, 0, data.Length);
        }

        // Reads and checks a pack. Throws with a readable message if it's broken.
        public static PackEntry Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length > MaxPackBytes) throw new InvalidOperationException("bigger than 8 MB");
            using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            {
                var json = zip.GetEntry("spawnable.json") ?? throw new InvalidOperationException("no spawnable.json inside");
                var obj = zip.GetEntry("model.obj") ?? throw new InvalidOperationException("no model.obj inside");
                SpawnableInfo info;
                using (var r = new StreamReader(json.Open())) info = Json.Deserialize<SpawnableInfo>(r.ReadToEnd());
                if (info == null || string.IsNullOrWhiteSpace(info.id)) throw new InvalidOperationException("spawnable.json has no id");
                var lines = new List<string>();
                using (var r = new StreamReader(obj.Open())) { string l; while ((l = r.ReadLine()) != null) lines.Add(l); }
                int tris = CountTriangles(lines);
                if (tris == 0 || tris > MaxTris) throw new InvalidOperationException($"model has {tris} triangles (1 to {MaxTris} allowed)");
                return new PackEntry { Path = path, Info = info, Hash = HashOf(bytes), Triangles = tris };
            }
        }
    }
}

namespace HornsModManager
{
    public sealed class MountainInfo
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string author { get; set; } = "";
        public string version { get; set; } = "";
        public string url { get; set; } = "";
        public string slot { get; set; } = "";
        public string unity { get; set; } = "";
    }

    public sealed class MountainEntry
    {
        public string Path;
        public MountainInfo Info;
        public string Hash;
        public long Size;
        public string Name => string.IsNullOrEmpty(Info.name) ? Info.id : Info.name;

        public string SlotName =>
            Info.slot == "Forest" ? "The Forest" : Info.slot == "Behemoth" ? "The Behemoth" : Info.slot == "GiantsLegs" ? "The Giant's Legs" : Info.slot;
    }

    // Mountain .goatie packs come out of the Unity SDK: mountain.json + mountain.bundle.
    public static class MountainPacks
    {
        public const long MaxPackBytes = 64L * 1024 * 1024;
        static readonly string[] SlotIds = { "Forest", "Behemoth", "GiantsLegs" };

        public static MountainEntry Read(string path)
        {
            var fi = new System.IO.FileInfo(path);
            if (fi.Length > MaxPackBytes) throw new InvalidOperationException("bigger than 64 MB");
            var bytes = System.IO.File.ReadAllBytes(path);
            using (var zip = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read))
            {
                var json = zip.GetEntry("mountain.json") ?? throw new InvalidOperationException("no mountain.json inside (is this a spawnable?)");
                if (zip.GetEntry("mountain.bundle") == null) throw new InvalidOperationException("no mountain.bundle inside");
                MountainInfo info;
                using (var r = new System.IO.StreamReader(json.Open()))
                    info = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<MountainInfo>(r.ReadToEnd());
                if (info == null || string.IsNullOrWhiteSpace(info.id)) throw new InvalidOperationException("mountain.json has no id");
                if (Array.IndexOf(SlotIds, info.slot) < 0) throw new InvalidOperationException("unknown spot '" + info.slot + "'");
                return new MountainEntry { Path = path, Info = info, Hash = SpawnablePacks.HashOf(bytes), Size = bytes.Length };
            }
        }

        public static bool IsMountain(string path)
        {
            try
            {
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path)) return zip.GetEntry("mountain.json") != null;
            }
            catch { return false; }
        }
    }
}
