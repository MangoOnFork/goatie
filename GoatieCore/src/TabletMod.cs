using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GoatieCore
{
    // The MOD tab on the player's tablet: a MOD button next to the (admin-only) Dev button on the Home screen, opening a
    // copy of the Trinkets page. It lists tiles from any mod (GGM.AddTabletButton), then your custom spawnables.
    internal static class TabletMod
    {
        static Tablet tablet;
        static GameObject panel, button;
        static Transform content;
        static TMP_Text title, count;
        static string toast;
        static float toastUntil;

        public static void Build(Tablet t)
        {
            if (panel) return;
            tablet = t;
            var home = t.homeTab ? t.homeTab.transform : null;
            var ui = home ? home.parent : null;
            var dev = home ? home.Find("Dev") : null;
            var trinkets = t.trinketUI_instantiateParent;
            while (trinkets && trinkets.parent != ui) trinkets = trinkets.parent;
            if (!ui || !dev || !trinkets) { Plugin.Log.LogWarning("Tablet layout changed, MOD tab not added"); return; }

            string listPath = Ui.PathFrom(trinkets, t.trinketUI_instantiateParent);
            bool was = trinkets.gameObject.activeSelf;
            trinkets.gameObject.SetActive(false);
            panel = UnityEngine.Object.Instantiate(trinkets.gameObject, ui, false); // plain copy: keeps the Back button's wiring
            trinkets.gameObject.SetActive(was);
            panel.name = "Mod";
            content = panel.transform.Find(listPath);
            Ui.ClearChildren(content);
            title = panel.transform.Find("Text (TMP)")?.GetComponent<TMP_Text>();
            count = panel.transform.Find("UnlockedCount")?.GetComponent<TMP_Text>();
            panel.transform.Find("TrinketSkinName")?.gameObject.SetActive(false);
            if (title) title.text = "MOD";
            t.otherTabs = t.otherTabs.Concat(new[] { panel }).ToArray();
            panel.AddComponent<Ticker>();

            // MOD button: a copy of the Dev button (same 15x15 square, same 10x10 icon slot) with the GGM logo.
            devButton = dev.gameObject;
            button = UnityEngine.Object.Instantiate(dev.gameObject, dev.parent, false);
            button.name = "Mod";
            var b = button.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(Open);
            var icon = button.transform.Find("Image")?.GetComponent<Image>();
            if (icon && Ui.Logo)
            {
                icon.sprite = Ui.Logo;
                icon.preserveAspect = true;
                icon.color = Color.white;
            }
            button.AddComponent<Ticker>();
            Place();
            Refresh();
            Plugin.Log.LogInfo("MOD tab added to the tablet");
        }

        static GameObject devButton;
        static bool? lastDev;

        static void Place()
        {
            if (!button || !devButton) return;
            bool devShown = devButton.activeSelf;
            if (lastDev == devShown) return;
            lastDev = devShown;
            var rt = (RectTransform)button.transform;
            var devRt = (RectTransform)devButton.transform;
            rt.anchoredPosition = devShown ? devRt.anchoredPosition + new Vector2(devRt.rect.width + 4f, 0f) : devRt.anchoredPosition;
        }

        public static void Refresh()
        {
            if (!button) return;
            bool on = Plugin.ModTablet.Value;
            button.SetActive(on);
            if (!on && panel && panel.activeSelf && tablet) tablet.DisplayHome();
        }

        static void Open()
        {
            tablet.SwitchTab(panel);
            Populate();
        }

        static void Populate()
        {
            Ui.ClearChildren(content);
            Sprite spawnIcon = TrinketsData.Instance?.trinkets?.FirstOrDefault(x => x != null && x.identifier == "BLOCKCUBE")?.icon;

            foreach (var mb in GGM.TabletButtons)
            {
                var m = mb;
                Tile(string.IsNullOrEmpty(m.Mod) ? m.Label : $"{m.Label}\n<size=70%>{m.Mod}</size>", null, () => m.Click?.Invoke());
            }
            foreach (var p in Spawnables.Installed)
            {
                var pack = p;
                Tile(pack.Name, spawnIcon, () => Spawnables.Spawn(pack));
            }
            Tile("Reload packs", null, () => { string r = Spawnables.Reload(); Populate(); return r; });

            if (count)
            {
                int n = GGM.TabletButtons.Count + Spawnables.Installed.Count;
                count.text = n == 1 ? "1 item" : n + " items";
                Ui.Fit(count);
                count.gameObject.SetActive(true);
            }
        }

        static void Tile(string label, Sprite icon, Func<string> click)
        {
            var go = UnityEngine.Object.Instantiate(tablet.trinketUI_prefab, content);
            var item = go.GetComponent<Item_TabletTrinketUI>();
            if (item == null) return;
            if (item.text)
            {
                item.text.text = label;
                Ui.Fit(item.text);
            }
            if (item.img)
            {
                item.img.sprite = icon;
                item.img.enabled = icon != null;
            }
            if (item.skinButton) item.skinButton.gameObject.SetActive(false);
            item.button.onClick.AddListener(() =>
            {
                string msg;
                try { msg = click(); }
                catch (Exception e) { msg = "Failed: " + e.Message; }
                Toast(msg);
            });
            UnityEngine.Object.Destroy(item); // just the data holder; the tile and its button stay
        }

        public static void Toast(string message)
        {
            if (string.IsNullOrEmpty(message) || !title) return;
            toast = message;
            toastUntil = Time.unscaledTime + 3f;
            title.text = message;
            Ui.Fit(title);
        }

        sealed class Ticker : MonoBehaviour
        {
            void Update()
            {
                Place();
                if (toast != null && Time.unscaledTime >= toastUntil && title)
                {
                    toast = null;
                    title.text = "MOD";
                }
            }
        }
    }

    [HarmonyPatch(typeof(Tablet), "Start")]
    static class TabletStartPatch
    {
        static void Postfix(Tablet __instance)
        {
            try { TabletMod.Build(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Couldn't add the MOD tab: " + e); }
        }
    }
}
