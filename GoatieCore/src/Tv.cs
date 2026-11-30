using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GoatieCore
{
    internal static class Tv
    {
        static NetRoomUI ui;
        static GameObject ggm, lobby;
        static SettingsTabs st;
        static GameObject tplToggle, tplSlider, tplButton, tplRow, tplText;
        static int shown = -1, settingsPage, mountainsPage;
        static string toast;
        static float toastUntil;
        static readonly List<(TMP_Text text, string original)> lobbyTitles = new List<(TMP_Text, string)>();

        const int RowsPerPage = 5;
        static readonly string[] PageNames = { "Lobbies", "Mountains", "Settings", "Mod Tablet" };

        internal static SettingsTabs Tabs => st;

        public static void Build(NetRoomUI netUi)
        {
            if (ggm) return;
            ui = netUi;
            var root = ui.transform;
            var options = root.Find("Options");
            var tabsBar = root.Find("Tabs");
            lobby = root.Find("Lobby")?.gameObject;
            if (!options || !tabsBar || !lobby) { Plugin.Log.LogWarning("TV layout changed, GGM tab not added"); return; }

            tplToggle = options.Find("Page_Audio/SubtitlesToggle")?.gameObject;
            tplSlider = options.Find("Page_Audio/MasterVolumeSlider")?.gameObject;
            tplButton = options.Find("Page_System/ResetGraphicsButton")?.gameObject;
            tplRow = options.Find("Page_System/ResetRow")?.gameObject;
            tplText = options.Find("Page_System/Version")?.gameObject;
            if (!tplToggle || !tplSlider || !tplButton || !tplText) { Plugin.Log.LogWarning("TV controls not found, GGM tab not added"); return; }

            // Copy Options while it's inactive so the copy doesn't wake up half-configured.
            bool was = options.gameObject.activeSelf;
            options.gameObject.SetActive(false);
            ggm = UnityEngine.Object.Instantiate(options.gameObject, root, false);
            options.gameObject.SetActive(was);
            ggm.name = "GGM";

            st = ggm.GetComponent<SettingsTabs>();
            var tabs = st.tabs;
            for (int i = PageNames.Length; i < tabs.Length; i++)
            {
                if (tabs[i].button) UnityEngine.Object.DestroyImmediate(tabs[i].button.gameObject);
                if (tabs[i].page) UnityEngine.Object.DestroyImmediate(tabs[i].page.gameObject);
            }
            var mine = new SettingsTabs.Tab[PageNames.Length];
            for (int i = 0; i < mine.Length; i++)
            {
                mine[i] = tabs[i];
                mine[i].name = PageNames[i];
                mine[i].steamOnly = false;
                mine[i].button.onClick = new Button.ButtonClickedEvent();
                mine[i].button.name = "Tab_" + PageNames[i].Replace(" ", "");
                // The copied icons are Options' (audio, comfort...), so drop them and centre the name instead.
                var icon = mine[i].button.transform.Find("Icon");
                if (icon) icon.gameObject.SetActive(false);
                mine[i].icon = null;
                var label = mine[i].button.transform.Find("Label")?.GetComponent<TMP_Text>();
                if (label)
                {
                    label.text = PageNames[i].Replace(" ", "\n");
                    label.rectTransform.anchoredPosition = Vector2.zero;
                    label.rectTransform.sizeDelta = ((RectTransform)mine[i].button.transform).rect.size * 0.92f;
                    label.alignment = TextAlignmentOptions.Center;
                    Ui.Fit(label, wrap: true);
                }
                mine[i].page.name = "Page_" + PageNames[i].Replace(" ", "");
                Ui.ClearChildren(mine[i].page);
            }
            st.tabs = mine;
            ui.tabs = ui.tabs.Concat(new[] { ggm }).ToArray();

            AddTopButton(tabsBar);

            foreach (var path in new[] { "NotInRoom/MainMenu/Text (TMP) (1)", "NotInRoom/JoinWithCode/Text (TMP)", "NotInRoom/JoinFromBrowser/Text (TMP)" })
            {
                var t = lobby.transform.Find(path)?.GetComponent<TMP_Text>();
                if (!t) continue;
                Ui.Fit(t);
                lobbyTitles.Add((t, t.text));
            }
            Lobbies.Changed += () => { UpdateLobbyTitles(); Refresh(); };
            Plugin.Log.LogInfo("GGM tab added to the spawn TV");
        }

        // A 4th tab button, same size as the others, in the free space after the last one.
        static void AddTopButton(Transform bar)
        {
            var originals = bar.GetComponentsInChildren<Button>(true).Where(b => b.transform.parent == bar).ToList();
            if (originals.Count == 0) return;
            foreach (var b in originals)
                b.onClick.AddListener(() => { if (lobby.activeSelf) Lobbies.SetModdedMode(false); });

            var rts = originals.Select(b => (RectTransform)b.transform).OrderBy(r => r.anchoredPosition.x).ToList();
            var copy = Ui.Clone(rts.Last().gameObject, bar, "tabButton GGM");
            Ui.SetText(copy, "GGM");
            copy.GetComponent<Button>().onClick.AddListener(() => ui.SwitchTab(ggm));

            var rt = (RectTransform)copy.transform;
            Vector2 step = rts.Count > 1 ? rts[rts.Count - 1].anchoredPosition - rts[rts.Count - 2].anchoredPosition : new Vector2(rt.rect.width + 1f, 0f);
            rt.anchoredPosition = rts.Last().anchoredPosition + step;

            var img = Ui.AddLogo(rt, 0.6f);
            var t = Ui.Text(copy);
            if (img && t) t.margin = new Vector4(rt.rect.height * 0.55f, 0f, 0f, 0f);
        }

        static void UpdateLobbyTitles()
        {
            foreach (var (text, original) in lobbyTitles)
                if (text) text.text = Lobbies.ModdedMode ? "<color=#ffb347>MODDED</color> " + original : original;
        }

        public static void OnShow(int index)
        {
            shown = index;
            if (st == null || index < 0 || index >= st.tabs.Length) return;
            var page = st.tabs[index].page;
            Ui.ClearChildren(page);
            if (toast != null && Time.unscaledTime < toastUntil) Text(page, "<color=#ffb347>" + toast + "</color>");
            switch (index)
            {
                case 0: LobbiesPage(page); break;
                case 1: MountainsPage(page); break;
                case 2: SettingsPage(page); break;
                case 3: TabletPage(page); break;
            }
            Traverse.Create(st).Method("Stack", new[] { typeof(RectTransform) }).GetValue(page);
        }

        static void Refresh()
        {
            if (ggm && ggm.activeInHierarchy && shown >= 0) OnShow(shown);
        }

        public static void Toast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            toast = message;
            toastUntil = Time.unscaledTime + 4f;
            Refresh();
        }

        static void LobbiesPage(RectTransform page)
        {
            string where = Lobbies.InModdedLobby ? "You're in a <color=#ffb347>modded</color> lobby"
                         : Lobbies.Current != null ? "You're in a normal lobby" : "You're not in a lobby";
            Text(page, where + (Lobbies.ModdedMode ? "  ·  modded matchmaking is on" : ""));
            Button(page, "Modded Quick Join", () => Go(() => ui.QuickJoin()));
            Button(page, "Browse Modded Lobbies", () => Go(() => ui.ActivateRoomBrowser()));
            Button(page, "Make or Join a Modded Room", () => Go(() => ui.RoomCodeTab()));
            Button(page, "Back to Normal Lobbies", () =>
            {
                Lobbies.SetModdedMode(false);
                ui.SwitchTab(lobby);
                ui.BackToMainMenu();
            });
            Text(page, "<size=80%>Only matches people running mods.</size>");
        }

        // Opens the game's own Lobby page in modded mode and runs one of its actions.
        static void Go(Action action)
        {
            Lobbies.SetModdedMode(true);
            ui.SwitchTab(lobby);
            if (ui.inRoomUI && ui.inRoomUI.activeSelf)
            {
                Toast("Leave your room first");
                return;
            }
            ui.BackToMainMenu();
            action();
        }

        static void SettingsPage(RectTransform page)
        {
            var rows = GGM.AllSettings();
            int pages = Mathf.Max(1, Mathf.CeilToInt(rows.Count / (float)RowsPerPage));
            settingsPage = Mathf.Clamp(settingsPage, 0, pages - 1);
            var slice = rows.Skip(settingsPage * RowsPerPage).Take(RowsPerPage).ToList();
            // Carry the section name over when a page starts in the middle of a mod.
            if (slice.Count > 0 && slice[0].Kind != GGM.Kind.Header)
                Header(page, slice[0].Mod + " (continued)");
            foreach (var s in slice) Row(page, s);
            if (pages > 1) Nav(page, pages);
        }

        // Each spot: what's there, go there, put the real one back. Then every installed mountain to summon.
        static void MountainsPage(RectTransform page)
        {
            if (!Mountains.Ready)
            {
                Header(page, "Custom Mountains");
                Text(page, "Coming soon!");
                Text(page, "<size=80%>Swap a mountain for one someone made, for the whole lobby.</size>");
                return;
            }
            var rows = new List<Action<RectTransform>>();
            foreach (var slot in Mountains.SlotIds)
            {
                string s = slot, custom = Mountains.CustomIn(slot);
                if (custom == null) continue;
                rows.Add(p => Text(p, $"{Mountains.SlotName(s)}: <color=#ffb347>{custom}</color>"));
                rows.Add(p => Button(p, "Go to " + custom, () => Toast(Mountains.GoTo(s))));
                rows.Add(p => Button(p, "Bring back " + Mountains.SlotName(s), () => Toast(Mountains.PutBack(s))));
            }
            var packs = Mountains.Installed;
            if (packs.Count == 0) rows.Add(p => Text(p, "No custom mountains installed. Add them in Goatie Mod Manager."));
            foreach (var m in packs)
            {
                var pack = m;
                rows.Add(p => Button(p, $"Summon {pack.Name}  ({Mountains.SlotName(pack.Info.slot)})", () => Toast(Mountains.Load(pack))));
            }
            rows.Add(p => Button(p, "Reload mountains", () => Toast(Mountains.Reload())));

            int pages = Mathf.Max(1, Mathf.CeilToInt(rows.Count / (float)RowsPerPage));
            mountainsPage = Mathf.Clamp(mountainsPage, 0, pages - 1);
            if (!Lobbies.InModdedLobby) Text(page, "<size=80%>Summoning works in modded lobbies</size>");
            foreach (var r in rows.Skip(mountainsPage * RowsPerPage).Take(RowsPerPage)) r(page);
            if (pages > 1) Pager(page, pages, () => mountainsPage, v => mountainsPage = v);
        }

        static void TabletPage(RectTransform page)
        {
            Toggle(page, "MOD tab on my tablet", () => Plugin.ModTablet.Value, v => { Plugin.ModTablet.Value = v; TabletMod.Refresh(); });
            Text(page, "Adds a MOD button to your tablet.");
            Text(page, $"{GGM.TabletButtons.Count} mod button{(GGM.TabletButtons.Count == 1 ? "" : "s")}  ·  {Spawnables.Installed.Count} spawnable{(Spawnables.Installed.Count == 1 ? "" : "s")} installed");
            Button(page, "Reload spawnable packs", () => Toast(Spawnables.Reload()));
        }

        static void Row(RectTransform page, GGM.Setting s)
        {
            try
            {
                switch (s.Kind)
                {
                    case GGM.Kind.Header: Header(page, s.Label); break;
                    case GGM.Kind.Text: Text(page, s.GetText?.Invoke() ?? ""); break;
                    case GGM.Kind.Toggle: Toggle(page, s.Label, s.GetBool, s.SetBool); break;
                    case GGM.Kind.Slider: Slider(page, s); break;
                    case GGM.Kind.Choice: Choice(page, s); break;
                    case GGM.Kind.Button: Button(page, s.Label, s.Click); break;
                }
            }
            catch (Exception e) { Text(page, $"<color=#ff6b6b>{s.Label}: {e.Message}</color>"); }
        }

        static void Header(RectTransform page, string label) => Text(page, $"<b><color=#8fcbff>{label}</color></b>");

        static void Text(RectTransform page, string text)
        {
            var go = Ui.Clone(tplText, page, "GGM Text");
            Ui.SetText(go, text);
            // Keep clear of the rail's divider line on the left.
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(84f, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(3f, rt.anchoredPosition.y);
        }

        static void Button(RectTransform page, string label, Action click)
        {
            var go = Ui.Clone(tplButton, page, "GGM Button " + label);
            Ui.SetText(go, label);
            go.GetComponent<Button>().onClick.AddListener(() =>
            {
                try { click?.Invoke(); }
                catch (Exception e) { Toast(label + " failed: " + e.Message); }
                Refresh();
            });
        }

        static void Toggle(RectTransform page, string label, Func<bool> get, Action<bool> set)
        {
            var go = Ui.Clone(tplToggle, page, "GGM Toggle " + label);
            Ui.SetText(go, label);
            var t = go.GetComponent<UnityEngine.UI.Toggle>();
            t.SetIsOnWithoutNotify(get());
            t.onValueChanged.AddListener(v =>
            {
                try { set(v); }
                catch (Exception e) { Toast(label + ": " + e.Message); }
            });
        }

        static void Slider(RectTransform page, GGM.Setting s)
        {
            var go = Ui.Clone(tplSlider, page, "GGM Slider " + s.Label);
            var sl = go.GetComponent<UnityEngine.UI.Slider>();
            var label = go.transform.Find("Label (1)")?.GetComponent<TMP_Text>() ?? Ui.Text(go);
            sl.minValue = s.Min;
            sl.maxValue = s.Max;
            sl.wholeNumbers = s.Whole;
            sl.SetValueWithoutNotify(s.GetFloat());
            void Show(float v) { if (label) label.text = $"{s.Label}: {v.ToString(s.Whole ? "0" : s.Format)}"; }
            Show(sl.value);
            sl.onValueChanged.AddListener(v =>
            {
                try { s.SetFloat(v); }
                catch (Exception e) { Toast(s.Label + ": " + e.Message); }
                Show(v);
            });
        }

        static void Choice(RectTransform page, GGM.Setting s)
        {
            var go = Ui.Clone(tplButton, page, "GGM Choice " + s.Label);
            void Show() => Ui.SetText(go, $"{s.Label}: {s.Options[Mathf.Clamp(s.GetIndex(), 0, s.Options.Length - 1)]}  ▸");
            Show();
            go.GetComponent<Button>().onClick.AddListener(() =>
            {
                try { s.SetIndex((s.GetIndex() + 1) % s.Options.Length); }
                catch (Exception e) { Toast(s.Label + ": " + e.Message); }
                Show();
            });
        }

        static void Nav(RectTransform page, int pages) => Pager(page, pages, () => settingsPage, v => settingsPage = v);

        static void Pager(RectTransform page, int pages, Func<int> get, Action<int> set)
        {
            if (tplRow && tplRow.GetComponentsInChildren<Button>(true).Length >= 2)
            {
                var go = Ui.Clone(tplRow, page, "GGM Pages");
                var b = go.GetComponentsInChildren<Button>(true);
                Ui.SetText(b[0].gameObject, "◀ Back");
                Ui.SetText(b[1].gameObject, $"Next ▶  ({get() + 1}/{pages})");
                b[0].onClick.AddListener(() => { set((get() + pages - 1) % pages); Refresh(); });
                b[1].onClick.AddListener(() => { set((get() + 1) % pages); Refresh(); });
            }
            else Button(page, $"Next page ({get() + 1}/{pages})", () => set((get() + 1) % pages));
        }
    }

    [HarmonyPatch(typeof(NetRoomUI), "Start")]
    static class NetRoomUIStartPatch
    {
        static void Postfix(NetRoomUI __instance)
        {
            try { Tv.Build(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Couldn't add the GGM tab: " + e); }
        }
    }

    [HarmonyPatch(typeof(SettingsTabs), nameof(SettingsTabs.Show))]
    static class SettingsTabsShowPatch
    {
        static void Postfix(SettingsTabs __instance, int index)
        {
            if (__instance != Tv.Tabs) return;
            try { Tv.OnShow(index); }
            catch (Exception e) { Plugin.Log.LogError("GGM page failed: " + e); }
        }
    }
}
