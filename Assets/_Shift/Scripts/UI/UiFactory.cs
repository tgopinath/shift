using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>Builds themed uGUI elements in code, so screens stay consistent with UiTheme.</summary>
    public static class UiFactory
    {
        public static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            var rt = Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return rt;
        }

        public static Image Image(RectTransform rt, Color color, Sprite sprite = null, bool raycast = true)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
        {
            var rt = Stretch("Label", parent);
            var t = rt.gameObject.AddComponent<Baniantree.LangText>();
            t.font = UiTheme.Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>Round on-screen action button with a label and an optional radial cooldown overlay.</summary>
        public static TouchButton ActionButton(string name, Transform parent, Vector2 anchor, Vector2 pos, float size, string label, out Text text, out Image cooldown)
        {
            var rt = Rect(name, parent, anchor, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(size, size));
            // Parent graphics draw before children: the root is the amber ring, the face sits inside it.
            Image(rt, new Color(UiTheme.Amber.r, UiTheme.Amber.g, UiTheme.Amber.b, 0.8f), UiSprites.Circle);
            var face = Rect("Face", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10, -10));
            var bg = Image(face, UiTheme.ButtonIdle, UiSprites.Circle, false);
            var cd = Stretch("Cooldown", rt);
            cooldown = Image(cd, new Color(0f, 0f, 0f, 0.55f), UiSprites.Circle, false);
            cooldown.type = UnityEngine.UI.Image.Type.Filled;
            cooldown.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
            cooldown.fillOrigin = 2;
            cooldown.fillClockwise = false;
            cooldown.fillAmount = 0f;
            text = Label(rt, label, UiTheme.FontButton, UiTheme.Text);
            var btn = rt.gameObject.AddComponent<TouchButton>();
            btn.background = bg;
            return btn;
        }

        /// <summary>Rounded rectangular menu button (uGUI Button, fires on click).</summary>
        public static Button MenuButton(string name, Transform parent, Vector2 pos, Vector2 size, string label, UnityAction onClick, Color? color = null)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var img = Image(rt, color ?? UiTheme.PurpleLight, UiSprites.Rounded);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var colors = b.colors;
            colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.85f);
            b.colors = colors;
            Label(rt, label, UiTheme.FontButton, UiTheme.Text);
            if (onClick != null) b.onClick.AddListener(onClick);
            return b;
        }

        /// <summary>Horizontal slider with themed track, fill and handle.</summary>
        public static Slider Slider(string name, Transform parent, Vector2 pos, Vector2 size, float min, float max, float value, Action<float> onChange)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var track = Stretch("Track", rt);
            Image(track, new Color(1f, 1f, 1f, 0.15f), UiSprites.Rounded);
            var fillArea = Rect("FillArea", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-size.y, 0));
            var fill = Rect("Fill", fillArea, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            Image(fill, UiTheme.Amber, UiSprites.Rounded, false);
            var handleArea = Rect("HandleArea", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-size.y, 0));
            var handle = Rect("Handle", handleArea, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.y * 1.4f, size.y * 0.4f)); // height stretches with the track
            var hImg = Image(handle, UiTheme.Text, UiSprites.Circle);
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = handle;
            s.targetGraphic = hImg;
            s.minValue = min;
            s.maxValue = max;
            s.value = value;
            s.onValueChanged.AddListener(v => onChange?.Invoke(v));
            return s;
        }
    }
}
