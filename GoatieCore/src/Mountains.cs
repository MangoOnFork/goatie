using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GoatieMarkers;
using HarmonyLib;
using Normal.Realtime;
using UnityEngine;
using UnityEngine.Networking;

namespace GoatieCore
{
    [Serializable]
    public sealed class MountainInfo
    {
        public string id = "";
        public string name = "";
        public string author = "";
        public string version = "1.0.0";
        public string url = "";
        public string slot = "";
        public string unity = "";
    }

    public sealed class MountainPack
    {
        public MountainInfo Info;
        public string Hash;
        public string File;
        public byte[] Zip;
        public string Name => string.IsNullOrEmpty(Info.name) ? Info.id : Info.name;
    }

    // Custom mountains. A mountain takes over one of the game's unloadable mountain spots (Forest, Behemoth, Giant's
    // Legs) for the whole lobby: the real one unloads the same way the lever does it, the custom one rises in its place.
    // Sync: an invisible networked marker named "goatie-map|<hash>|<slot>|<url>" lives in the room until the last player
    // leaves, so late joiners get the same mountain. Deleting the marker puts the real mountain back for everyone.
    public static class Mountains
    {
        public const string Prefix = "goatie-map|";
        public const long MaxPackBytes = 64L * 1024 * 1024;

        // Custom mountains are "coming soon" for the first public release. Flip to true to turn them on.
        public static readonly bool Ready = false;

        public static string Dir => Path.Combine(Spawnables.Root, "mountains");
        static string CacheDir => Path.Combine(Spawnables.CacheDir, "mountains");

        // Bottom-centre of each spot in world space, from the game's own colliders.
        static readonly Dictionary<string, Vector3> SlotBase = new Dictionary<string, Vector3>
        {
            ["Forest"] = new Vector3(229.1f, -16.0f, 1.2f),
            ["Behemoth"] = new Vector3(51.9f, -9.1f, 300.7f),
            ["GiantsLegs"] = new Vector3(28.4f, -1.8f, -74.9f),
        };

        sealed class Active
        {
            public string Slot;
            public MountainPack Pack;
            public GameObject Root;
            public MapTag Marker;
            public Transform Spawn;
            public List<GoatieCheckpoint> Checkpoints = new List<GoatieCheckpoint>();
            public GoatieSummit Summit;
            public Bounds Box;
            public float StartedAt;
            public bool Summited;
            public Transform Checkpoint;
        }

        static readonly List<MountainPack> installed = new List<MountainPack>();
        static readonly Dictionary<string, MountainPack> byHash = new Dictionary<string, MountainPack>();
        static readonly Dictionary<string, Active> active = new Dictionary<string, Active>();
        static readonly HashSet<string> downloading = new HashSet<string>();
        static readonly Dictionary<string, string> failed = new Dictionary<string, string>();
        static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        static GameObject holder;
        static bool scanned, restoring;

        public static IReadOnlyList<MountainPack> Installed { get { if (!scanned) Reload(); return installed; } }
        public static IEnumerable<string> SlotIds => SlotBase.Keys;
        public static string SlotName(string id) => Slots.TryGet(id, out var s) ? s.Name : id;
        public static string CustomIn(string slot) => active.TryGetValue(slot, out var a) && a.Pack != null ? a.Pack.Name : null;
        internal static bool Occupied(string slot) => active.ContainsKey(slot) && !restoring;

        // ---- packs ----

        public static string Reload()
        {
            scanned = true;
            installed.Clear();
            int broken = 0;
            foreach (var dir in new[] { Dir, CacheDir })
            {
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(dir, "*.goatie"))
                {
                    try
                    {
                        var p = LoadPack(File.ReadAllBytes(f), f);
                        if (dir == Dir && installed.All(x => x.Hash != p.Hash)) installed.Add(p);
                    }
                    catch (Exception e) { broken++; Plugin.Log.LogWarning($"bad mountain {Path.GetFileName(f)}: {e.Message}"); }
                }
            }
            installed.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return $"{installed.Count} mountain{(installed.Count == 1 ? "" : "s")}" + (broken > 0 ? $", {broken} broken" : "");
        }

        static MountainPack LoadPack(byte[] bytes, string file)
        {
            if (bytes.Length > MaxPackBytes) throw new InvalidOperationException("bigger than 64 MB");
            string hash = Spawnables.HashOf(bytes);
            if (byHash.TryGetValue(hash, out var known)) return known;
            MountainInfo info;
            using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            {
                var json = zip.GetEntry("mountain.json") ?? throw new InvalidOperationException("no mountain.json");
                if (zip.GetEntry("mountain.bundle") == null) throw new InvalidOperationException("no mountain.bundle");
                using (var r = new StreamReader(json.Open())) info = JsonUtility.FromJson<MountainInfo>(r.ReadToEnd());
            }
            if (info == null || string.IsNullOrEmpty(info.id)) throw new InvalidOperationException("mountain.json has no id");
            if (!SlotBase.ContainsKey(info.slot)) throw new InvalidOperationException("unknown spot '" + info.slot + "'");
            var pack = new MountainPack { Info = info, Hash = hash, File = file, Zip = bytes };
            byHash[hash] = pack;
            return pack;
        }

        static byte[] BundleBytes(MountainPack p)
        {
            using (var zip = new ZipArchive(new MemoryStream(p.Zip), ZipArchiveMode.Read))
            using (var s = zip.GetEntry("mountain.bundle").Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        // ---- player actions ----

        public static string Load(MountainPack pack)
        {
            if (!Ready) return "Custom mountains are coming soon";
            if (!Lobbies.InModdedLobby) return "Only works in modded lobbies";
            if (Realtime.instances == null || Realtime.instances.Count == 0) return "Not in a room";
            string slot = pack.Info.slot;
            if (active.TryGetValue(slot, out var cur) && cur.Pack?.Hash == pack.Hash) return pack.Name + " is already up";
            if (cur?.Marker) Realtime.Destroy(cur.Marker.gameObject);
            string name = Prefix + pack.Hash + "|" + slot + "|" + Uri.EscapeDataString(pack.Info.url ?? "");
            try
            {
                Realtime.Instantiate(name, SlotBase[slot] + Vector3.down * 300f, Quaternion.identity, new Realtime.InstantiateOptions
                {
                    ownedByClient = false,
                    destroyWhenOwnerLeaves = false,
                    destroyWhenLastClientLeaves = true,
                });
            }
            catch (Exception e) { return "Couldn't load it: " + e.Message; }
            return $"Summoning {pack.Name}...";
        }

        public static string PutBack(string slot)
        {
            if (!active.TryGetValue(slot, out var a)) return SlotName(slot) + " is already the real one";
            if (a.Marker) Realtime.Destroy(a.Marker.gameObject);
            else Remove(slot);
            return "Bringing back " + SlotName(slot);
        }

        public static string GoTo(string slot)
        {
            var mgr = HighHornsManager.Manager;
            if (!mgr || !active.TryGetValue(slot, out var a) || !a.Root) return "That mountain isn't up";
            if (mgr.isTeleporting) return null;
            Vector3 at = a.Spawn ? a.Spawn.position : a.Box.center + Vector3.up * a.Box.extents.y;
            mgr.MarkFreeTeleport();
            _ = mgr.GoTo(at + Vector3.up * 0.5f);
            return "Off to " + a.Pack.Name;
        }

        // ---- the networked marker ----

        public sealed class MapTag : MonoBehaviour
        {
            public string Hash, Slot, Url;
            void Start() => OnMarker(this);
            void OnDestroy() => OnMarkerGone(this);
        }

        internal static GameObject MarkerTemplate(string prefabName)
        {
            if (templates.TryGetValue(prefabName, out var t) && t) return t;
            var parts = prefabName.Split('|');
            if (parts.Length < 4) return null;
            var src = Resources.Load<GameObject>("Trinkets/BlockCube");
            if (!src) return null;
            if (!holder)
            {
                holder = new GameObject("goatie mountain markers");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            bool was = src.activeSelf;
            src.SetActive(false);
            try { t = UnityEngine.Object.Instantiate(src, holder.transform); }
            finally { src.SetActive(was); }
            t.name = prefabName;
            // Invisible and untouchable: only the networked view/transform are left doing anything.
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var g in t.GetComponentsInChildren<Grip>(true)) UnityEngine.Object.DestroyImmediate(g);
            var rb = t.GetComponent<Rigidbody>();
            if (rb) { rb.isKinematic = true; rb.useGravity = false; }
            var tag = t.AddComponent<MapTag>();
            tag.Hash = parts[1];
            tag.Slot = parts[2];
            tag.Url = Uri.UnescapeDataString(parts[3]);
            t.SetActive(true);
            templates[prefabName] = t;
            return t;
        }

        static void OnMarker(MapTag tag)
        {
            if (!Ready || !SlotBase.ContainsKey(tag.Slot)) return;
            if (!scanned) Reload();
            if (byHash.TryGetValue(tag.Hash, out var pack)) Show(tag, pack);
            else Fetch(tag);
        }

        static void OnMarkerGone(MapTag tag)
        {
            if (active.TryGetValue(tag.Slot, out var a) && a.Marker == tag) Remove(tag.Slot);
        }

        // ---- swapping ----

        static void Show(MapTag tag, MountainPack pack)
        {
            if (!tag) return;
            if (active.TryGetValue(tag.Slot, out var old))
            {
                if (old.Pack?.Hash == pack.Hash) { old.Marker = tag; return; }
                DestroyNow(old);
                active.Remove(tag.Slot);
            }

            string want = (pack.Info.unity ?? "").Split('.').Take(2).Aggregate("", (a, b) => a + b + ".");
            string have = Application.unityVersion.Split('.').Take(2).Aggregate("", (a, b) => a + b + ".");
            if (want.Length > 0 && want != have)
                Plugin.Log.LogWarning($"{pack.Name} was built with Unity {pack.Info.unity}, the game is {Application.unityVersion}. It may not load.");

            GameObject prefab = null;
            AssetBundle bundle = null;
            try
            {
                bundle = AssetBundle.LoadFromMemory(BundleBytes(pack));
                var all = bundle ? bundle.LoadAllAssets<GameObject>() : new GameObject[0];
                prefab = all.FirstOrDefault(g => g.GetComponent<GoatieMountain>()) ?? all.FirstOrDefault();
            }
            catch (Exception e) { Plugin.Log.LogError("Couldn't open " + pack.Name + ": " + e); }
            if (!prefab)
            {
                if (bundle) bundle.Unload(true);
                GGM.Message(pack.Name + " couldn't load");
                return;
            }

            UnloadReal(tag.Slot);
            var a = new Active { Slot = tag.Slot, Pack = pack, Marker = tag, StartedAt = Time.time };
            Vector3 basePos = SlotBase[tag.Slot];
            a.Root = UnityEngine.Object.Instantiate(prefab, basePos, Quaternion.identity);
            a.Root.name = "goatie mountain " + pack.Info.id;
            bundle.Unload(false);
            Convert(a);
            active[tag.Slot] = a;
            Runner.Get().StartCoroutine(Rise(a.Root.transform, basePos, Height(a.Root)));
            GGM.Message(pack.Name + " is here");
        }

        static void Remove(string slot)
        {
            if (!active.TryGetValue(slot, out var a)) return;
            active.Remove(slot);
            if (a.Root) Runner.Get().StartCoroutine(Sink(a.Root, slot));
            else LoadReal(slot);
        }

        static void DestroyNow(Active a)
        {
            if (a.Root) UnityEngine.Object.Destroy(a.Root);
        }

        // How tall the mountain really is, so it rises and sinks by its own height.
        static float Height(GameObject root)
        {
            var rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return 150f;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return Mathf.Clamp(b.max.y - root.transform.position.y, 10f, 300f) + 5f;
        }

        static IEnumerator Rise(Transform t, Vector3 to, float height)
        {
            Vector3 from = to + Vector3.down * height;
            for (float k = 0; k < 1f && t; k += Time.deltaTime / 4f)
            {
                float e = 1f - Mathf.Pow(1f - k, 3f);
                t.position = Vector3.LerpUnclamped(from, to, e);
                yield return null;
            }
            if (t) t.position = to;
        }

        static IEnumerator Sink(GameObject root, string slot)
        {
            Vector3 from = root.transform.position;
            Vector3 to = from + Vector3.down * Height(root);
            for (float k = 0; k < 1f && root; k += Time.deltaTime / 2.5f)
            {
                root.transform.position = Vector3.Lerp(from, to, k * k);
                yield return null;
            }
            if (root) UnityEngine.Object.Destroy(root);
            LoadReal(slot);
        }

        static MountainUnloadLever Lever(string slot) =>
            UnityEngine.Object.FindObjectsByType<MountainUnloadLever>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(l => l.mountainId == slot);

        static void UnloadReal(string slot)
        {
            if (!MountainLoader.IsLoaded(slot)) return;
            MountainLoader.Unload(slot);
            var lever = Lever(slot);
            if (lever) { lever.unloadBurst?.Play(); lever.unloadSound?.Play(); }
        }

        static void LoadReal(string slot)
        {
            if (active.ContainsKey(slot) || MountainLoader.IsLoaded(slot)) return;
            var entries = Traverse.Create(typeof(MountainLoader)).Field("Entries").GetValue() as IDictionary;
            var entry = entries != null && entries.Contains(slot) ? entries[slot] : null;
            if (entry != null) Traverse.Create(entry).Field("readyAt").SetValue(0f);
            restoring = true;
            try { MountainLoader.Load(slot); }
            finally { restoring = false; }
            var lever = Lever(slot);
            if (lever) { lever.loadBurst?.Play(); lever.loadSound?.Play(); }
        }

        // ---- turning markers into the game's pieces ----

        static void Convert(Active a)
        {
            var root = a.Root;
            foreach (var c in root.GetComponentsInChildren<GoatieClimbable>(true))
                foreach (var col in c.GetComponentsInChildren<Collider>(true))
                    if (!col.isTrigger && !col.GetComponent<Grip>()) col.gameObject.AddComponent<Grip>().type = Grip.GripType.Basic;

            PhysicsMaterial ice = null;
            foreach (var c in root.GetComponentsInChildren<GoatieIce>(true))
                foreach (var col in c.GetComponentsInChildren<Collider>(true))
                {
                    if (!col.GetComponent<NoWalk>()) col.gameObject.AddComponent<NoWalk>();
                    col.sharedMaterial = ice ??= new PhysicsMaterial("goatie ice") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
                }
            foreach (var c in root.GetComponentsInChildren<GoatieNoWalk>(true))
                foreach (var col in c.GetComponentsInChildren<Collider>(true))
                    if (!col.GetComponent<NoWalk>()) col.gameObject.AddComponent<NoWalk>();
            foreach (var c in root.GetComponentsInChildren<GoatieKillZone>(true))
                foreach (var col in c.GetComponentsInChildren<Collider>(true))
                {
                    col.isTrigger = true;
                    if (!col.GetComponent<KillZone>()) col.gameObject.AddComponent<KillZone>();
                }

            a.Spawn = root.GetComponentInChildren<GoatieSpawn>(true)?.transform;
            a.Checkpoints = root.GetComponentsInChildren<GoatieCheckpoint>(true).OrderBy(c => c.order).ToList();
            a.Summit = root.GetComponentInChildren<GoatieSummit>(true);
            var size = Slots.TryGet(a.Slot, out var s) ? s.Size : new Vector3(150, 150, 150);
            a.Box = new Bounds(SlotBase[a.Slot] + Vector3.up * size.y / 2f, size + Vector3.one * 40f);
        }

        sealed class KillZone : MonoBehaviour
        {
            void OnTriggerEnter(Collider other)
            {
                var rig = PhysicsRig.instance;
                if (rig && other.attachedRigidbody == rig.mainRb && HighHornsManager.Manager) HighHornsManager.Manager.Die();
            }
        }

        // ---- checkpoints and summit while you're on a custom mountain ----

        internal static Transform CheckpointFor(Vector3 pos)
        {
            foreach (var a in active.Values)
                if (a.Root && a.Box.Contains(pos)) return a.Checkpoint ? a.Checkpoint : a.Spawn;
            return null;
        }

        static void Tick()
        {
            var rig = PhysicsRig.instance;
            if (!rig || active.Count == 0) return;
            Vector3 p = rig.headTarget.position;
            foreach (var a in active.Values)
            {
                if (!a.Root) continue;
                if (!a.Box.Contains(p))
                {
                    a.Checkpoint = null;
                    a.Summited = false;
                    a.StartedAt = Time.time;
                    continue;
                }
                foreach (var c in a.Checkpoints)
                    if (c && (a.Checkpoint == null || a.Checkpoints.IndexOf(c) > a.Checkpoints.FindIndex(x => x && x.transform == a.Checkpoint))
                          && (c.transform.position - p).sqrMagnitude < c.radius * c.radius)
                    {
                        a.Checkpoint = c.transform;
                        GGM.Message("Checkpoint");
                    }
                if (a.Summit && !a.Summited && (a.Summit.transform.position - p).sqrMagnitude < a.Summit.radius * a.Summit.radius)
                {
                    a.Summited = true;
                    var time = TimeSpan.FromSeconds(Time.time - a.StartedAt);
                    GGM.Message($"Summit! {a.Pack.Name} in {(int)time.TotalMinutes}:{time.Seconds:00}");
                }
            }
        }

        // ---- downloading ----

        static void Fetch(MapTag tag)
        {
            if (downloading.Contains(tag.Hash) || failed.ContainsKey(tag.Hash)) return;
            string why = Spawnables.CanDownload(tag.Url);
            if (why != null)
            {
                failed[tag.Hash] = why;
                GGM.Message("Couldn't get the custom mountain: " + why);
                return;
            }
            downloading.Add(tag.Hash);
            Runner.Get().StartCoroutine(Download(tag));
        }

        static IEnumerator Download(MapTag tag)
        {
            GGM.Message("Downloading a custom mountain...");
            using (var req = UnityWebRequest.Get(tag.Url))
            {
                req.timeout = 120;
                req.redirectLimit = 4;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if ((long)req.downloadedBytes > MaxPackBytes) { req.Abort(); break; }
                    yield return null;
                }
                downloading.Remove(tag.Hash);
                var data = req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null;
                if (data == null || data.Length > MaxPackBytes || Spawnables.HashOf(data) != tag.Hash)
                {
                    failed[tag.Hash] = data == null ? req.error : "the file at the link doesn't match";
                    GGM.Message("Couldn't get the custom mountain: " + failed[tag.Hash]);
                    yield break;
                }
                try
                {
                    Directory.CreateDirectory(CacheDir);
                    string file = Path.Combine(CacheDir, tag.Hash + ".goatie");
                    File.WriteAllBytes(file, data);
                    var pack = LoadPack(data, file);
                    if (tag) Show(tag, pack);
                }
                catch (Exception e) { failed[tag.Hash] = e.Message; GGM.Message("Bad mountain pack: " + e.Message); }
            }
        }

        sealed class Runner : MonoBehaviour
        {
            static Runner inst;
            public static Runner Get()
            {
                if (inst) return inst;
                var go = new GameObject("goatie mountains");
                DontDestroyOnLoad(go);
                return inst = go.AddComponent<Runner>();
            }
            void Update() => Tick();
        }

        internal static void Init() => Runner.Get();
    }

    // The lever (and its load zone) can't bring the real mountain back while a custom one holds the spot.
    [HarmonyPatch(typeof(MountainLoader), nameof(MountainLoader.Load))]
    static class MountainLoaderLoadPatch
    {
        static bool Prefix(string mountainId, ref bool __result)
        {
            if (!Mountains.Occupied(mountainId)) return true;
            __result = false;
            return false;
        }
    }

    // Dying on a custom mountain sends you to its checkpoint instead of the game's.
    [HarmonyPatch(typeof(HighHornsManager), nameof(HighHornsManager.Die))]
    static class DiePatch
    {
        static bool Prefix(HighHornsManager __instance)
        {
            var rig = PhysicsRig.instance;
            if (!rig || __instance.isTeleporting) return true;
            var cp = Mountains.CheckpointFor(rig.headTarget.position);
            if (!cp) return true;
            __instance.deathsThisRun++;
            _ = __instance.GoTo(cp.position + Vector3.up * 0.5f);
            return false;
        }
    }
}
