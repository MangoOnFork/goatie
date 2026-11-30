using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GoatieCore
{
    internal static class Ui
    {
        // Game scripts on the TV that would act on their own if cloned (graphics settings, progress reset, keyboards).
        static readonly string[] StripTypes = { "SettingControl", "ResetProgressButton", "MountainTimeOption", "KeyboardOpen", "SteamKeyboardHint", "RoomBrowserItem", "Item_TabletTrinketUI" };

        public static GameObject Clone(GameObject src, Transform parent, string name)
        {
            var go = Object.Instantiate(src, parent, false);
            go.name = name;
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m && StripTypes.Contains(m.GetType().Name)).ToList())
                Object.DestroyImmediate(mb);
            foreach (var b in go.GetComponentsInChildren<Button>(true)) b.onClick = new Button.ButtonClickedEvent();
            foreach (var t in go.GetComponentsInChildren<Toggle>(true)) t.onValueChanged = new Toggle.ToggleEvent();
            foreach (var s in go.GetComponentsInChildren<Slider>(true)) s.onValueChanged = new Slider.SliderEvent();
            foreach (var t in go.GetComponentsInChildren<TMP_Text>(true)) Fit(t);
            go.SetActive(true);
            return go;
        }

        // Shrink text to fit its box instead of spilling out. Never grows past the size it was designed at.
        public static void Fit(TMP_Text t, bool wrap = false)
        {
            if (!t) return;
            if (!t.enableAutoSizing)
            {
                t.fontSizeMax = t.fontSize;
                t.fontSizeMin = Mathf.Max(0.1f, t.fontSize * 0.25f);
                t.enableAutoSizing = true;
            }
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
        }

        static Sprite logo;

        public static Sprite Logo
        {
            get
            {
                if (logo) return logo;
                try
                {
                    using (var s = typeof(Ui).Assembly.GetManifestResourceStream("goatie_logo.png"))
                    using (var ms = new System.IO.MemoryStream())
                    {
                        if (s == null) return null;
                        s.CopyTo(ms);
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "GGM logo", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                        tex.LoadImage(ms.ToArray());
                        logo = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        logo.name = "GGM logo";
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("GGM logo didn't load: " + e.Message); }
                return logo;
            }
        }

        // Small square logo on the left of a button, `heightFraction` of the button's height.
        public static Image AddLogo(Transform button, float heightFraction)
        {
            if (!Logo) return null;
            var go = new GameObject("GGM Logo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = button.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(button, false);
            var img = go.GetComponent<Image>();
            img.sprite = Logo;
            img.preserveAspect = true;
            img.raycastTarget = false;
            float h = ((RectTransform)button).rect.height;
            float s = h * heightFraction;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(s, s);
            rt.anchoredPosition = new Vector2((h - s) / 2f, 0f);
            return img;
        }

        public static TMP_Text Text(GameObject go) => go ? go.GetComponentInChildren<TMP_Text>(true) : null;

        public static void SetText(GameObject go, string text)
        {
            var t = Text(go);
            if (t) t.text = text;
        }

        public static Transform Find(Transform root, string path) => root ? root.Find(path) : null;

        public static void ClearChildren(Transform t)
        {
            if (!t) return;
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        public static string PathFrom(Transform root, Transform t)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (var x = t; x && x != root; x = x.parent) parts.Insert(0, x.name);
            return string.Join("/", parts);
        }
    }
}
