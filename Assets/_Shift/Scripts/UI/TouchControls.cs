using UnityEngine;
using UnityEngine.EventSystems;

namespace Shift.UI
{
    public static class JoystickMath
    {
        /// <summary>Pixel offset from the stick centre → -1..1 value, with a radial dead zone rescaled so output starts at 0.</summary>
        public static Vector2 Compute(Vector2 offsetPixels, float radiusPixels, float deadZone)
        {
            if (radiusPixels <= 0f) return Vector2.zero;
            Vector2 v = Vector2.ClampMagnitude(offsetPixels / radiusPixels, 1f);
            float m = v.magnitude;
            if (m <= deadZone) return Vector2.zero;
            float scaled = (m - deadZone) / (1f - deadZone);
            return v / m * scaled;
        }

        /// <summary>Screen drag in pixels → camera degrees, independent of resolution.</summary>
        public static Vector2 DragToDegrees(Vector2 pixels, float screenHeight, float degreesPerScreenHeight = 180f) =>
            screenHeight <= 0f ? Vector2.zero : pixels / screenHeight * degreesPerScreenHeight;
    }

    /// <summary>Floating joystick: appears where the thumb lands inside its zone.</summary>
    public sealed class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform stickBase;
        public RectTransform knob;
        public float radius = 130f;
        [Range(0f, 0.5f)] public float deadZone = 0.12f;

        private RectTransform _zone;
        private Vector2 _restPosition;
        private int _pointer = -1;
        private Canvas _canvas;

        public Vector2 Value { get; private set; }
        public bool IsActive => _pointer != -1;

        private void Awake()
        {
            _zone = (RectTransform)transform;
            _canvas = GetComponentInParent<Canvas>();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointer != -1) return;
            _pointer = e.pointerId;
            _restPosition = stickBase.anchoredPosition; // where the HUD (or the layout editor) put it
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_zone, e.position, e.pressEventCamera, out var local))
                stickBase.anchoredPosition = local - LocalOffset();
            SetAlpha(1f);
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != _pointer) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(stickBase, e.position, e.pressEventCamera, out var local)) return;
            Vector2 clamped = Vector2.ClampMagnitude(local, radius);
            knob.anchoredPosition = clamped;
            Value = JoystickMath.Compute(local, radius, deadZone);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != _pointer) return;
            Release();
        }

        private void OnDisable() => Release();

        private void Release()
        {
            bool moved = IsActive;
            _pointer = -1;
            Value = Vector2.zero;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
            if (moved && stickBase != null) stickBase.anchoredPosition = _restPosition;
            SetAlpha(0.45f);
        }

        // Zone pivot/anchors are bottom-left; base is anchored bottom-left too.
        private Vector2 LocalOffset() => -_zone.rect.size * _zone.pivot;

        private void SetAlpha(float a)
        {
            var g = stickBase != null ? stickBase.GetComponent<CanvasGroup>() : null;
            if (g != null) g.alpha = a;
        }
    }

    /// <summary>Drag anywhere free on the right side to turn the camera. Supports a second simultaneous finger.</summary>
    public sealed class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private int _pointer = -1;
        private Vector2 _accumulatedPixels;

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointer == -1) _pointer = e.pointerId;
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId == _pointer) _accumulatedPixels += e.delta;
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId == _pointer) _pointer = -1;
        }

        private void OnDisable() { _pointer = -1; _accumulatedPixels = Vector2.zero; }

        /// <summary>Degrees turned since the last call.</summary>
        public Vector2 ConsumeDegrees()
        {
            var d = JoystickMath.DragToDegrees(_accumulatedPixels, Screen.height);
            _accumulatedPixels = Vector2.zero;
            return d;
        }
    }

    /// <summary>On-screen button. Latches taps shorter than a frame so the player never misses one.</summary>
    public sealed class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public UnityEngine.UI.Image background;
        private int _pointer = -1;
        private bool _latched;

        public bool Held => _pointer != -1;
        public bool Interactable { get; set; } = true;

        public void OnPointerDown(PointerEventData e)
        {
            if (!Interactable || LayoutDraggable.Editing || _pointer != -1) return;
            _pointer = e.pointerId;
            _latched = true;
            if (background != null) background.color = UiTheme.ButtonPressed;
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != _pointer) return;
            _pointer = -1;
            if (background != null) background.color = UiTheme.ButtonIdle;
        }

        private void OnDisable()
        {
            _pointer = -1;
            _latched = false;
            if (background != null) background.color = UiTheme.ButtonIdle;
        }

        /// <summary>True if held now or tapped since the last read.</summary>
        public bool ReadAndClear()
        {
            bool v = Held || _latched;
            _latched = false;
            return v;
        }

        /// <summary>True once per press (for buttons that toggle UI rather than feed held input).</summary>
        public bool ConsumePress()
        {
            bool v = _latched;
            _latched = false;
            return v;
        }

        /// <summary>Press from code (keyboard shortcut, selector).</summary>
        public void Latch() => _latched = true;
    }

    /// <summary>Lets the player drag an on-screen control to a new spot while the layout editor is open.</summary>
    public sealed class LayoutDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        public static bool Editing { get; set; }
        private RectTransform _rt;
        private Canvas _canvas;

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _canvas = GetComponentInParent<Canvas>();
        }

        public void OnBeginDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            if (!Editing) return;
            float scale = _canvas != null ? _canvas.scaleFactor : 1f;
            _rt.anchoredPosition += e.delta / Mathf.Max(0.01f, scale);
        }
    }

    /// <summary>Keeps children inside the device safe area (notches, rounded corners).</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private Rect _applied;

        private void OnEnable() => Apply();
        private void Update() { if (Screen.safeArea != _applied) Apply(); }

        private void Apply()
        {
            var rt = (RectTransform)transform;
            Rect sa = Screen.safeArea;
            _applied = sa;
            if (Screen.width <= 0 || Screen.height <= 0) return;
            rt.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            rt.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
