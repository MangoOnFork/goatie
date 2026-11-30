using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using Normal.Realtime;
using UnityEngine;
using UnityEngine.Networking;

namespace GoatieCore
{

    [Serializable]
    public sealed class SpawnableInfo
    {
        public string id = "";
        public string name = "";
        public string author = "";
        public string version = "1.0.0";
        public string url = "";
        public float mass = 1f;
        public float scale = 1f;
        public string collider = "convex"; // convex | box | sphere
    }

    public sealed class SpawnPack
    {
        public SpawnableInfo Info;
        public string Hash;
        public string File;
        public Mesh Mesh;
        public Material Material;
        public bool BuiltIn;
        public string Name => string.IsNullOrEmpty(Info.name) ? Info.id : Info.name;
    }

    // Marks an instance (and the runtime prefab it was made from) as a Goatie spawnable.
    public sealed class GoatieTag : MonoBehaviour
    {
        public string Hash;
        public bool Applied;

        void Start() => Spawnables.Register(this);
        void OnDestroy() => Spawnables.Unregister(this);
    }

    public static class Spawnables
    {
        public const string Prefix = "goatie|";
        public const long MaxPackBytes = 8L * 1024 * 1024;
        public const int MaxTris = 30000;

        public static string Root => Path.Combine(BepInEx.Paths.BepInExRootPath, "goatie");
        public static string InstalledDir => Path.Combine(Root, "spawnables");
        public static string CacheDir => Path.Combine(Root, "cache");

        static readonly Dictionary<string, SpawnPack> packs = new Dictionary<string, SpawnPack>();     // by hash
        static readonly List<SpawnPack> installed = new List<SpawnPack>();
        static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>(); // by prefab name
        static readonly List<GoatieTag> live = new List<GoatieTag>();
        static readonly HashSet<string> downloading = new HashSet<string>();
        static readonly Dictionary<string, string> failed = new Dictionary<string, string>();          // hash -> reason
        static GameObject holder;
        static bool scanned;

        public static IReadOnlyList<SpawnPack> Installed { get { EnsureScanned(); return installed; } }
        public static string LastError;

        static void EnsureScanned() { if (!scanned) Reload(); }

        public static string Reload()
        {
            scanned = true;
            installed.Clear();
            var errors = new List<string>();
            foreach (var dir in new[] { InstalledDir, CacheDir })
            {
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(dir, "*.goatie"))
                {
                    try
                    {
                        var p = LoadPack(File.ReadAllBytes(f), f);
                        if (dir == InstalledDir && !installed.Any(x => x.Hash == p.Hash)) installed.Add(p);
                    }
                    catch (Exception e) { errors.Add(Path.GetFileName(f) + ": " + e.Message); }
                }
            }
            installed.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            // Built-in packs ship inside GoatieCore.dll, so every player has the exact same file and nothing downloads.
            foreach (var res in BuiltInPacks)
            {
                try
                {
                    var p = LoadPack(ReadResource(res), "builtin:" + res);
                    p.BuiltIn = true;
                    installed.RemoveAll(x => x.Hash == p.Hash || x.Info.id == p.Info.id);
                    installed.Insert(0, p);
                }
                catch (Exception e) { errors.Add(res + " (built in): " + e.Message); }
            }
            foreach (var e in errors) Debug.LogWarning("[goatie] bad pack " + e);
            return $"{installed.Count} spawnable{(installed.Count == 1 ? "" : "s")} loaded" + (errors.Count > 0 ? $", {errors.Count} broken (see log)" : "");
        }

        static readonly string[] BuiltInPacks = { "cone_buddy.goatie" };

        static byte[] ReadResource(string name)
        {
            using (var s = typeof(Spawnables).Assembly.GetManifestResourceStream(name))
            using (var ms = new MemoryStream())
            {
                if (s == null) throw new InvalidOperationException("missing from GoatieCore.dll");
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static string HashOf(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }

        static SpawnPack LoadPack(byte[] bytes, string file)
        {
            if (bytes.Length > MaxPackBytes) throw new InvalidOperationException("pack is bigger than 8 MB");
            string hash = HashOf(bytes);
            if (packs.TryGetValue(hash, out var known)) return known;

            SpawnableInfo info;
            string[] objLines;
            byte[] png = null;
            using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            {
                var json = Entry(zip, "spawnable.json") ?? throw new InvalidOperationException("no spawnable.json");
                var obj = Entry(zip, "model.obj") ?? throw new InvalidOperationException("no model.obj");
                info = JsonUtility.FromJson<SpawnableInfo>(Encoding.UTF8.GetString(Read(json, 64 * 1024)));
                objLines = Encoding.UTF8.GetString(Read(obj, 32 * 1024 * 1024)).Split('\n');
                var tex = Entry(zip, "texture.png");
                if (tex != null) png = Read(tex, 16 * 1024 * 1024);
            }
            if (info == null || string.IsNullOrWhiteSpace(info.id)) throw new InvalidOperationException("spawnable.json has no id");
            info.mass = Mathf.Clamp(info.mass <= 0 ? 1f : info.mass, 0.05f, 50f);
            info.scale = Mathf.Clamp(info.scale <= 0 ? 1f : info.scale, 0.01f, 20f);

            var pack = new SpawnPack { Info = info, Hash = hash, File = file };
            pack.Mesh = ObjMesh.Parse(objLines, "goatie " + info.id, info.scale, feetPivot: false, maxTris: MaxTris);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "goatie " + info.id };
            if (png == null || !texture.LoadImage(png)) { texture.SetPixel(0, 0, Color.white); texture.Apply(); }
            if (texture.width > 2048 || texture.height > 2048) throw new InvalidOperationException("texture is bigger than 2048 px");
            texture.filterMode = FilterMode.Point;
            pack.Material = ObjMesh.MakeMaterial(texture);
            packs[hash] = pack;
            return pack;
        }

        static ZipArchiveEntry Entry(ZipArchive z, string name) =>
            z.Entries.FirstOrDefault(e => string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), name, StringComparison.OrdinalIgnoreCase));

        static byte[] Read(ZipArchiveEntry e, long cap)
        {
            if (e.Length > cap) throw new InvalidOperationException(e.FullName + " is too big");
            using (var s = e.Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                if (ms.Length > cap) throw new InvalidOperationException(e.FullName + " is too big");
                return ms.ToArray();
            }
        }

        public static string PrefabName(SpawnPack p) => Prefix + p.Hash + "|" + Uri.EscapeDataString(p.Info.id) + "|" + Uri.EscapeDataString(p.Info.url ?? "");

        static bool Parse(string prefabName, out string hash, out string id, out string url)
        {
            hash = id = url = null;
            var parts = prefabName.Split('|');
            if (parts.Length < 4 || parts[0] + "|" != Prefix || parts[1].Length != 16) return false;
            hash = parts[1].ToLowerInvariant();
            id = Uri.UnescapeDataString(parts[2]);
            url = Uri.UnescapeDataString(parts[3]);
            return true;
        }

        // Called by Normcore (through the patched default prefab loader) for every goatie spawn, ours and other players'.
        public static GameObject TemplateFor(string prefabName)
        {
            if (templates.TryGetValue(prefabName, out var t) && t) return t;
            if (!Parse(prefabName, out var hash, out _, out var url)) return null;
            EnsureScanned();

            var src = Resources.Load<GameObject>("Trinkets/BlockCube");
            if (src == null) { Debug.LogError("[goatie] Block Cube trinket not found, can't build spawnables"); return null; }
            if (holder == null)
            {
                holder = new GameObject("goatie templates");
                holder.SetActive(false); // children never Awake, but keep activeSelf so instances come out active
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            bool was = src.activeSelf;
            src.SetActive(false);
            try { t = UnityEngine.Object.Instantiate(src, holder.transform); }
            finally { src.SetActive(was); }
            t.name = prefabName;
            t.AddComponent<GoatieTag>().Hash = hash;
            t.SetActive(true);
            if (packs.TryGetValue(hash, out var pack)) Apply(t, pack);
            else Fetch(hash, url);
            templates[prefabName] = t;
            return t;
        }

        // Swaps Block Cube's look and collider for the pack's. Works on the template and on live instances.
        static void Apply(GameObject go, SpawnPack pack)
        {
            var mf = go.GetComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            if (mf) mf.sharedMesh = pack.Mesh;
            if (mr) mr.sharedMaterial = pack.Material;

            foreach (var c in go.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
            Collider col;
            switch ((pack.Info.collider ?? "").ToLowerInvariant())
            {
                case "box":
                    var box = go.AddComponent<BoxCollider>();
                    box.center = pack.Mesh.bounds.center;
                    box.size = pack.Mesh.bounds.size;
                    col = box;
                    break;
                case "sphere":
                    var sph = go.AddComponent<SphereCollider>();
                    sph.center = pack.Mesh.bounds.center;
                    sph.radius = pack.Mesh.bounds.extents.magnitude * 0.6f;
                    col = sph;
                    break;
                default:
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = pack.Mesh;
                    mc.convex = true;
                    col = mc;
                    break;
            }
            col.contactOffset = Mathf.Max(col.contactOffset, 0.02f);

            var rb = go.GetComponent<Rigidbody>();
            if (rb) rb.mass = pack.Info.mass;
            // Grip caches its collider in Awake; point it at the new one.
            var grip = go.GetComponent<Grip>();
            if (grip) Traverse.Create(grip).Property("Collider").SetValue(col);
            var tag = go.GetComponent<GoatieTag>();
            if (tag) tag.Applied = true;
        }

        internal static void Register(GoatieTag t)
        {
            if (!live.Contains(t)) live.Add(t);
            if (!t.Applied && packs.TryGetValue(t.Hash, out var p)) Apply(t.gameObject, p);
        }

        internal static void Unregister(GoatieTag t) => live.Remove(t);

        public static string Spawn(SpawnPack pack) => Spawn(pack, out _);

        /// <summary>Spawns a custom spawnable in front of you (modded lobbies only). Returns a message for the player.</summary>
        public static string Spawn(SpawnPack pack, out GameObject spawned)
        {
            spawned = null;
            var rig = PhysicsRig.instance;
            if (rig == null) return "Not in game yet";
            if (!Lobbies.InModdedLobby) return "Only works in modded lobbies";
            if (SpectatorOnly.Active) return "Can't spawn in spectator mode";
            if (string.IsNullOrEmpty(pack.Info.url)) LastError = "No download link, others won't see it unless they have it";

            Transform cam = rig.mainCam ? rig.mainCam.transform : rig.headTarget;
            Vector3 pos = cam.position + cam.forward * 0.85f;
            GameObject go;
            try
            {
                go = Realtime.Instantiate(PrefabName(pack), pos, Quaternion.LookRotation(-cam.forward),
                                          new Realtime.InstantiateOptions { ownedByClient = true, destroyWhenOwnerLeaves = true });
            }
            catch (Exception e) { return "Spawn failed (in a room?): " + e.Message; }
            if (go == null) return "Spawn failed (in a room?)";

            var mgr = HighHornsManager.Manager;
            var despawn = go.AddComponent<IdleDespawn>();
            if (mgr && mgr.tablet) despawn.idleSeconds = mgr.tablet.trinketIdleDespawnSeconds;

            // Count towards the room's trinket cap, same as the tablet.
            var mine = Mine();
            mine.Add(go);
            int cap = Mathf.Max(1, RoomSettings.MaxTrinkets);
            while (mine.Count > cap)
            {
                if (mine[0]) Realtime.Destroy(mine[0]);
                mine.RemoveAt(0);
            }
            spawned = go;
            Spawned?.Invoke(go, pack);
            return "Spawned " + pack.Name;
        }

        /// <summary>Fired after you spawn a custom spawnable (other mods can resize it, tag it, etc).</summary>
        public static event Action<GameObject, SpawnPack> Spawned;

        // The tablet's own list of your spawned trinkets, so custom spawns share the room's trinket cap.
        public static List<GameObject> Mine()
        {
            var tab = HighHornsManager.Manager ? HighHornsManager.Manager.tablet : null;
            var l = tab ? Traverse.Create(tab).Field("trinketsSpawned").GetValue<List<GameObject>>() : null;
            l?.RemoveAll(g => !g);
            return l ?? new List<GameObject>();
        }

        public static void ClearCache()
        {
            if (Directory.Exists(CacheDir)) foreach (var f in Directory.GetFiles(CacheDir, "*.goatie")) { try { File.Delete(f); } catch { } }
            failed.Clear();
        }

        static void Fetch(string hash, string url)
        {
            if (downloading.Contains(hash) || failed.ContainsKey(hash)) return;
            string why = CanDownload(url);
            if (why != null)
            {
                failed[hash] = why;
                Debug.Log($"[goatie] not downloading spawnable {hash}: {why}");
                return;
            }
            downloading.Add(hash);
            Runner.Get().StartCoroutine(Download(hash, url));
        }

        public static string CanDownload(string url)
        {
            if (!Plugin.AutoDownload.Value) return "auto-download is off";
            if (string.IsNullOrEmpty(url)) return "the pack has no download link";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return "link isn't https";
            var hosts = (Plugin.DownloadHosts.Value ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (!hosts.Any(h => string.Equals(u.Host, h.Trim(), StringComparison.OrdinalIgnoreCase))) return u.Host + " isn't an allowed host";
            return null;
        }

        static IEnumerator Download(string hash, string url)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 30;
                req.redirectLimit = 4;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if ((long)req.downloadedBytes > MaxPackBytes) { req.Abort(); break; }
                    yield return null;
                }
                downloading.Remove(hash);
                byte[] data = req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null;
                if (data == null) { failed[hash] = "download failed: " + req.error; Debug.LogWarning($"[goatie] {url}: {req.error}"); yield break; }
                if (data.Length > MaxPackBytes) { failed[hash] = "pack too big"; yield break; }
                if (HashOf(data) != hash) { failed[hash] = "the file at the link doesn't match what was spawned"; Debug.LogWarning($"[goatie] hash mismatch for {url}"); yield break; }
                try
                {
                    Directory.CreateDirectory(CacheDir);
                    string file = Path.Combine(CacheDir, hash + ".goatie");
                    File.WriteAllBytes(file, data);
                    var pack = LoadPack(data, file);
                    foreach (var kv in templates.Where(kv => kv.Value && kv.Value.GetComponent<GoatieTag>()?.Hash == hash)) Apply(kv.Value, pack);
                    foreach (var t in live.ToList()) if (t && t.Hash == hash) Apply(t.gameObject, pack);
                    Debug.Log($"[goatie] downloaded spawnable {pack.Name} ({data.Length / 1024} KB)");
                }
                catch (Exception e) { failed[hash] = e.Message; Debug.LogWarning("[goatie] bad downloaded pack: " + e.Message); }
            }
        }

        public static string Status()
        {
            if (downloading.Count > 0) return $"Downloading {downloading.Count} spawnable(s)...";
            return failed.Count > 0 ? $"{failed.Count} spawnable(s) couldn't download: {failed.Values.Last()}" : null;
        }

        internal sealed class Runner : MonoBehaviour
        {
            static Runner inst;
            public static Runner Get()
            {
                if (inst) return inst;
                var go = new GameObject("goatie downloads");
                UnityEngine.Object.DontDestroyOnLoad(go);
                return inst = go.AddComponent<Runner>();
            }
        }
    }

    // Normcore loads prefabs by name through DefaultRealtimePrefabDelegate (Resources.Load). Goatie names are built here.
    [HarmonyPatch(typeof(DefaultRealtimePrefabDelegate), nameof(DefaultRealtimePrefabDelegate.LoadRealtimePrefab))]
    static class GoatiePrefabPatch
    {
        static bool Prefix(RealtimePrefabMetadata prefabMetadata, ref GameObject __result)
        {
            string n = prefabMetadata.prefabName;
            if (n != null && n.StartsWith(Mountains.Prefix, StringComparison.Ordinal))
            {
                try { __result = Mountains.MarkerTemplate(n); }
                catch (Exception e) { Debug.LogError("[goatie] couldn't build mountain marker " + n + ": " + e); __result = null; }
                return false;
            }
            if (n == null || !n.StartsWith(Spawnables.Prefix, StringComparison.Ordinal)) return true;
            try { __result = Spawnables.TemplateFor(n); }
            catch (Exception e) { Debug.LogError("[goatie] couldn't build spawnable " + n + ": " + e); __result = null; }
            return false;
        }
    }
}
