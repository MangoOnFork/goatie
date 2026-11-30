using UnityEngine;

namespace GoatieMarkers
{
    // Components for building HIGH HORNS mountains in Unity. They only hold data; Goatie Core turns them into the
    // game's real pieces when the mountain loads. This DLL ships in both the SDK and Goatie Core so bundles resolve.

    public static class Slots
    {
        public struct Slot
        {
            public string Id, Name;
            public Vector3 Size;
            public Slot(string id, string name, Vector3 size) { Id = id; Name = name; Size = size; }
        }

        // Footprints measured from the game's colliders; height is open sky, capped at 300 m. Your mountain has to fit: x/z centred on the origin,
        // y from 0 (the origin) up.
        public static readonly Slot[] All =
        {
            new Slot("Forest", "The Forest", new Vector3(205f, 300f, 276f)),
            new Slot("Behemoth", "The Behemoth", new Vector3(121f, 300f, 139f)),
            new Slot("GiantsLegs", "The Giant's Legs", new Vector3(149f, 300f, 146f)),
        };

        public static bool TryGet(string id, out Slot slot)
        {
            foreach (var s in All)
                if (s.Id == id) { slot = s; return true; }
            slot = default;
            return false;
        }
    }

    public enum SlotId { Forest, Behemoth, GiantsLegs }

    [DisallowMultipleComponent]
    public class GoatieMountain : MonoBehaviour
    {
        public string mountainName = "My Mountain";
        public string author = "";
        public string version = "1.0.0";
        [Tooltip("Which game mountain this one replaces while it's loaded")]
        public SlotId slot = SlotId.GiantsLegs;
        [Tooltip("Optional https link (GitHub, Thunderstore, catbox.moe) where you'll upload the .goatie, so other players can download it")]
        public string downloadUrl = "";

        void OnDrawGizmos()
        {
            if (!Slots.TryGet(slot.ToString(), out var s)) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(new Vector3(0f, s.Size.y / 2f, 0f), s.Size);
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.06f);
            Gizmos.DrawCube(new Vector3(0f, s.Size.y / 2f, 0f), s.Size);
        }
    }

    [Tooltip("Hands can grab every collider on this object and its children")]
    public class GoatieClimbable : MonoBehaviour { }

    [Tooltip("Slippery, and you can't walk on it")]
    public class GoatieIce : MonoBehaviour { }

    [Tooltip("You can't walk on it (you can still climb it if it's Climbable)")]
    public class GoatieNoWalk : MonoBehaviour { }

    [Tooltip("Touching any collider here sends you back to your last checkpoint")]
    public class GoatieKillZone : MonoBehaviour { }

    public class GoatieSpawn : MonoBehaviour
    {
        void OnDrawGizmos() => Marker(transform, Color.green, 1f);

        internal static void Marker(Transform t, Color c, float r)
        {
            Gizmos.color = c;
            Gizmos.DrawWireSphere(t.position, r);
            Gizmos.DrawLine(t.position, t.position + t.forward * r * 2f);
        }
    }

    public class GoatieCheckpoint : MonoBehaviour
    {
        [Tooltip("Lower numbers come first")]
        public int order;
        [Tooltip("How close you have to get to save it")]
        public float radius = 3f;
        void OnDrawGizmos() => GoatieSpawn.Marker(transform, Color.cyan, radius);
    }

    public class GoatieSummit : MonoBehaviour
    {
        public float radius = 4f;
        void OnDrawGizmos() => GoatieSpawn.Marker(transform, Color.yellow, radius);
    }
}
