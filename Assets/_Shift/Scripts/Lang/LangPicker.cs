using System;
using UnityEngine;
using UnityEngine.UI;

namespace Baniantree
{
    /// <summary>Full-screen language list, each name in its own script. Opens over the given canvas; tap outside to close.</summary>
    public static class LangPicker
    {
        /// <param name="canvas">Any transform of the canvas to cover.</param>
        /// <param name="done">Called after a pick or a close.</param>
        public static GameObject Open(Transform canvas, Color accent, Action click = null, Action done = null)
        {
            var top = canvas.GetComponentInParent<Canvas>().rootCanvas;
            var size = ((RectTransform)top.transform).rect.size;
            bool wide = size.x > size.y;
            float unit = Mathf.Min(size.x, size.y) / 1080f;

            var dim = Box("LanguagePicker", top.transform, new Color(0, 0, 0, 0.72f));
            dim.anchorMin = Vector2.zero; dim.anchorMax = Vector2.one; dim.offsetMin = dim.offsetMax = Vector2.zero;
            dim.SetAsLastSibling();
            void Close() { if (dim != null) UnityEngine.Object.Destroy(dim.gameObject); done?.Invoke(); }
            dim.gameObject.AddComponent<Button>().onClick.AddListener(Close);

            int cols = wide ? 3 : 2, rows = Mathf.CeilToInt(Lang.All.Length / (float)cols);
            float cw = (wide ? 440 : 450) * unit, ch = (wide ? 120 : 130) * unit, gap = 24 * unit, pad = 40 * unit, head = 120 * unit;
            var panel = Box("Panel", dim, new Color(0.11f, 0.12f, 0.2f, 1f));
            panel.sizeDelta = new Vector2(cols * cw + (cols - 1) * gap + 2 * pad, rows * ch + (rows - 1) * gap + 2 * pad + head);
            panel.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // taps on the panel don't close it

            Label(panel, "Language", null, Mathf.RoundToInt(56 * unit), Color.white, new Vector2(0, panel.sizeDelta.y / 2 - pad - head * 0.35f), new Vector2(panel.sizeDelta.x, head));
            for (int i = 0; i < Lang.All.Length; i++)
            {
                var (code, name) = Lang.All[i];
                bool on = code == Lang.Code;
                var b = Box("Lang_" + code, panel, on ? accent : new Color(1, 1, 1, 0.14f));
                b.sizeDelta = new Vector2(cw, ch);
                b.anchoredPosition = new Vector2((i % cols - (cols - 1) / 2f) * (cw + gap),
                    panel.sizeDelta.y / 2 - pad - head - ch / 2 - i / cols * (ch + gap));
                Label(b, name, code, Mathf.RoundToInt(42 * unit), on ? new Color(0.1f, 0.1f, 0.16f) : Color.white, Vector2.zero, b.sizeDelta);
                b.gameObject.AddComponent<Button>().onClick.AddListener(() => { click?.Invoke(); Lang.Set(code); Close(); });
            }
            return dim.gameObject;
        }

        /// <summary>Keeps the chosen language's own name on a button's label.</summary>
        public static void ShowName(Text label)
        {
            var t = (LangText)label;
            t.Fixed = LangText.OwnName;
            t.text = Lang.Name;
        }

        static RectTransform Box(string name, Transform parent, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            go.AddComponent<Image>().color = c;
            return rt;
        }

        static void Label(Transform parent, string text, string code, int size, Color c, Vector2 pos, Vector2 box)
        {
            var go = new GameObject("Label", typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var t = go.AddComponent<LangText>();
            t.Fixed = code;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter; t.color = c;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = text;
        }
    }
}
