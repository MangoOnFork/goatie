using System.Collections.Generic;
using HarmonyLib;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;

namespace GoatieCore
{
    public static class Lobbies
    {
        public const string PublicTag = "m";
        public const string MarkerKey = "goatie";

        // Session choice, not saved: the game starts in normal matchmaking every launch.
        public static bool ModdedMode { get; set; }

        public static event System.Action Changed;
        internal static void RaiseChanged() { try { Changed?.Invoke(); } catch { } }

        public static Lobby Current => NetMan.instance != null ? NetMan.instance.currentLobby : null;

        public static bool IsModded(Lobby lobby)
        {
            if (lobby?.Data == null) return false;
            if (lobby.Data.TryGetValue(MarkerKey, out var m) && m?.Value == "1") return true;
            return lobby.Data.TryGetValue("priv", out var p) && p?.Value == PublicTag;
        }

        // True when the lobby we're in was made by a modded player. Custom spawnables only work here.
        public static bool InModdedLobby => IsModded(Current);

        public static void SetModdedMode(bool on)
        {
            if (ModdedMode == on) return;
            ModdedMode = on;
            RaiseChanged();
        }
    }

    [HarmonyPatch(typeof(NetMan), "LobbyOptions")]
    static class LobbyOptionsPatch
    {
        static void Postfix(bool isPrivate, CreateLobbyOptions __result)
        {
            // Modded mode, or remaking a modded lobby that dropped its host.
            if (__result == null || !(Lobbies.ModdedMode || Lobbies.InModdedLobby)) return;
            __result.Data ??= new Dictionary<string, DataObject>();
            if (!isPrivate)
                __result.Data["priv"] = new DataObject(DataObject.VisibilityOptions.Public, Lobbies.PublicTag, DataObject.IndexOptions.S1);
            __result.Data[Lobbies.MarkerKey] = new DataObject(DataObject.VisibilityOptions.Public, "1", DataObject.IndexOptions.S2);
        }
    }

    [HarmonyPatch(typeof(NetMan), "PublicOnly", MethodType.Getter)]
    static class PublicOnlyPatch
    {
        static void Postfix(ref QueryFilter __result)
        {
            if (Lobbies.ModdedMode)
                __result = new QueryFilter(QueryFilter.FieldOptions.S1, Lobbies.PublicTag, QueryFilter.OpOptions.EQ);
        }
    }

    // "Room code: ABCD  (modded)" on the TV while in a modded lobby.
    [HarmonyPatch(typeof(NetRoomUI), "RefreshRoomText")]
    static class RoomTextPatch
    {
        static void Postfix(NetRoomUI __instance)
        {
            if (Lobbies.InModdedLobby && __instance.inRoomNameText && !__instance.inRoomNameText.text.Contains("(modded)"))
                __instance.inRoomNameText.text += "  <color=#ffb347>(modded)</color>";
        }
    }
}
