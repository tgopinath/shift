using System.Collections.Generic;
using Shift.Disguise;
using Shift.Movement;
using Shift.Players;
using Shift.SaveSystem;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>
    /// In-match HUD for the single-player prototype: joystick, look area, jump / disguise /
    /// interact / rotate buttons, disguise selector, toast messages and the menu. Built in code
    /// from UiTheme. Phase 6 adds the configurable button layout and the hider/seeker variants.
    /// </summary>
    [RequireComponent(typeof(TouchInputSource))]
    public sealed class GameHud : MonoBehaviour
    {
        [SerializeField] private PlayerRoot player;
        [SerializeField] private string titleScene = "Bootstrap";

        private TouchInputSource _input;
        private DisguiseController _disguise;
        private Interactor _interactor;
        private TouchButton _disguiseButton, _interactButton, _rotateL, _rotateR;
        private Text _disguiseLabel, _interactPrompt, _toast, _fps;
        private Image _disguiseCooldown, _interactProgress;
        private GameObject _selector, _menu;
        private Button _copyButton;
        private Text _copyLabel;
        private float _toastUntil;
        private byte _aimedId;
        private float _smoothedDt = 1f / 60f;

        public bool SelectorOpen => _selector != null && _selector.activeSelf;
        public bool MenuOpen => _menu != null && _menu.activeSelf;
        public TouchInputSource Input => _input;

        public void Bind(PlayerRoot p) => player = p;

        private void Awake()
        {
            _input = GetComponent<TouchInputSource>();
            Build();
        }

        private void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerRoot>();
            if (player == null) return;
            player.SetInputSource(_input);
            player.Feedback += ShowToast;
            _disguise = player.GetComponent<DisguiseController>();
            _interactor = player.GetComponent<Interactor>();
            BuildSelector();
        }

        private void OnDestroy()
        {
            if (player != null) player.Feedback -= ShowToast;
            Time.timeScale = 1f;
        }

        // ---------- build ----------

        private void Build()
        {
            var canvasGo = new GameObject("HudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.6f;

            // Look area under everything, full screen (not inside safe area: edges still turn the camera).
            var look = UiFactory.Stretch("LookArea", canvasGo.transform);
            UiFactory.Image(look, new Color(0, 0, 0, 0));
            _input.lookArea = look.gameObject.AddComponent<TouchLookArea>();

            var safe = UiFactory.Stretch("SafeArea", canvasGo.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // Joystick zone: lower-left 42% × 75%.
            var zone = UiFactory.Rect("JoystickZone", safe, Vector2.zero, new Vector2(0.42f, 0.75f), Vector2.zero, Vector2.zero, Vector2.zero);
            UiFactory.Image(zone, new Color(0, 0, 0, 0));
            var stickBase = UiFactory.Rect("StickBase", zone, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(260, 250), new Vector2(280, 280));
            UiFactory.Image(stickBase, new Color(0.1f, 0.08f, 0.22f, 0.55f), UiSprites.Circle, false);
            stickBase.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
            var knob = UiFactory.Rect("Knob", stickBase, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130, 130));
            UiFactory.Image(knob, new Color(UiTheme.Amber.r, UiTheme.Amber.g, UiTheme.Amber.b, 0.9f), UiSprites.Circle, false);
            var joy = zone.gameObject.AddComponent<VirtualJoystick>();
            joy.stickBase = stickBase;
            joy.knob = knob;
            _input.joystick = joy;

            // Action cluster, bottom-right.
            var br = new Vector2(1f, 0f);
            _input.jump = UiFactory.ActionButton("Jump", safe, br, new Vector2(-190, 190), 200, "JUMP", out _, out _);
            _disguiseButton = UiFactory.ActionButton("Disguise", safe, br, new Vector2(-430, 150), 170, "SHIFT", out _disguiseLabel, out _disguiseCooldown);
            _interactButton = UiFactory.ActionButton("Interact", safe, br, new Vector2(-200, 440), 160, "USE", out _, out _interactProgress);
            _interactProgress.color = new Color(UiTheme.Amber.r, UiTheme.Amber.g, UiTheme.Amber.b, 0.55f);
            _interactProgress.fillClockwise = true;
            _input.interact = _interactButton;
            _rotateL = UiFactory.ActionButton("RotateLeft", safe, br, new Vector2(-560, 330), 120, "<", out _, out _);
            _rotateR = UiFactory.ActionButton("RotateRight", safe, br, new Vector2(-400, 350), 120, ">", out _, out _);
            _input.rotateLeft = _rotateL;
            _input.rotateRight = _rotateR;

            var promptRt = UiFactory.Rect("InteractPrompt", safe, br, br, new Vector2(1f, 0.5f), new Vector2(-300, 440), new Vector2(560, 80));
            _interactPrompt = UiFactory.Label(promptRt, "", UiTheme.FontBody, UiTheme.Text, TextAnchor.MiddleRight);

            // Menu button, top-left.
            var tl = new Vector2(0f, 1f);
            var menuRt = UiFactory.Rect("MenuButton", safe, tl, tl, new Vector2(0.5f, 0.5f), new Vector2(90, -80), new Vector2(110, 110));
            var menuImg = UiFactory.Image(menuRt, UiTheme.ButtonIdle, UiSprites.Rounded);
            var menuBtn = menuRt.gameObject.AddComponent<Button>();
            menuBtn.targetGraphic = menuImg;
            menuBtn.onClick.AddListener(() => SetMenu(true));
            UiFactory.Label(menuRt, "II", 44, UiTheme.Text);

            // Toast, top-centre.
            var toastRt = UiFactory.Rect("Toast", safe, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -50), new Vector2(1000, 90));
            _toast = UiFactory.Label(toastRt, "", 42, UiTheme.Amber);
            _toast.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);

            // FPS, top-right (development builds and Editor only).
            var fpsRt = UiFactory.Rect("Fps", safe, Vector2.one, Vector2.one, Vector2.one, new Vector2(-30, -24), new Vector2(300, 50));
            _fps = UiFactory.Label(fpsRt, "", 28, UiTheme.TextDim, TextAnchor.UpperRight, FontStyle.Normal);
            _fps.gameObject.SetActive(Debug.isDebugBuild);

            _menu = BuildMenu(safe).gameObject;
            _menu.SetActive(false);
        }

        private void BuildSelector()
        {
            var safe = transform.Find("HudCanvas/SafeArea");
            var panel = UiFactory.Rect("DisguiseSelector", safe, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 760));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(1000, 80));
            UiFactory.Label(titleRt, "Choose a disguise", 52, UiTheme.Amber);

            var list = new List<DisguiseDefinition>();
            if (_disguise != null && _disguise.Catalog != null) list.AddRange(_disguise.Catalog.disguises);
            const int cols = 5;
            const float cell = 230f, gap = 24f;
            float width = cols * cell + (cols - 1) * gap;
            for (int i = 0; i < list.Count; i++)
            {
                var def = list[i];
                if (def == null) continue;
                int c = i % cols, r = i / cols;
                var pos = new Vector2(-width / 2 + cell / 2 + c * (cell + gap), 130 - r * (cell + gap));
                byte id = def.id;
                var b = UiFactory.MenuButton("Disguise_" + def.displayName, panel, pos, new Vector2(cell, cell),
                    $"{def.displayName}\n<size=24>{(i + 1) % 10}</size>", () => Choose(id), Color.Lerp(def.uiColor, UiTheme.Purple, 0.35f));
                b.GetComponentInChildren<Text>().supportRichText = true;
            }

            _copyButton = UiFactory.MenuButton("CopyAimed", panel, new Vector2(-260, -300), new Vector2(560, 100), "Copy", () => Choose(_aimedId), UiTheme.Orange);
            _copyLabel = _copyButton.GetComponentInChildren<Text>();
            UiFactory.MenuButton("Close", panel, new Vector2(300, -300), new Vector2(300, 100), "Close", () => SetSelector(false), UiTheme.Purple);

            _selector = panel.gameObject;
            _selector.SetActive(false);
            panel.SetSiblingIndex(_menu.transform.GetSiblingIndex()); // menu stays on top
        }

        private RectTransform BuildMenu(Transform safe)
        {
            var dim = UiFactory.Stretch("Menu", safe);
            UiFactory.Image(dim, new Color(0.02f, 0.02f, 0.08f, 0.75f));
            var panel = UiFactory.Rect("Panel", dim, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 820));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(800, 90));
            UiFactory.Label(titleRt, "Paused", UiTheme.FontTitle, UiTheme.Amber);

            UiFactory.MenuButton("Resume", panel, new Vector2(0, 220), new Vector2(600, 100), "Resume", () => SetMenu(false), UiTheme.Orange);

            var sensRt = UiFactory.Rect("SensLabel", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 110), new Vector2(700, 60));
            var sensLabel = UiFactory.Label(sensRt, "", UiTheme.FontBody, UiTheme.Text);
            void RefreshSens() => sensLabel.text = $"Look sensitivity  {ControlSettings.LookSensitivity:0.0}×";
            RefreshSens();
            UiFactory.Slider("Sensitivity", panel, new Vector2(0, 50), new Vector2(640, 36),
                ControlSettings.MinSensitivity, ControlSettings.MaxSensitivity, ControlSettings.LookSensitivity,
                v => { ControlSettings.LookSensitivity = v; RefreshSens(); });

            Button invert = null, vibrate = null;
            invert = UiFactory.MenuButton("InvertY", panel, new Vector2(0, -60), new Vector2(600, 90), "", () =>
            {
                ControlSettings.InvertY = !ControlSettings.InvertY;
                invert.GetComponentInChildren<Text>().text = InvertText();
            }, UiTheme.Purple);
            invert.GetComponentInChildren<Text>().text = InvertText();
            vibrate = UiFactory.MenuButton("Vibration", panel, new Vector2(0, -170), new Vector2(600, 90), "", () =>
            {
                ControlSettings.Vibration = !ControlSettings.Vibration;
                vibrate.GetComponentInChildren<Text>().text = VibrationText();
            }, UiTheme.Purple);
            vibrate.GetComponentInChildren<Text>().text = VibrationText();

            UiFactory.MenuButton("Leave", panel, new Vector2(0, -300), new Vector2(600, 100), "Leave to title", Leave, new Color(0.55f, 0.18f, 0.3f));
            return dim;
        }

        private static string InvertText() => "Invert look: " + (ControlSettings.InvertY ? "On" : "Off");
        private static string VibrationText() => "Vibration: " + (ControlSettings.Vibration ? "On" : "Off");

        // ---------- behaviour ----------

        private void Update()
        {
            _smoothedDt = Mathf.Lerp(_smoothedDt, Time.unscaledDeltaTime, 0.05f);
            if (_fps.gameObject.activeSelf) _fps.text = $"{1f / _smoothedDt:0} fps";

            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SetMenu(!MenuOpen);
            if (kb != null && kb.fKey.wasPressedThisFrame && !MenuOpen) OnDisguisePressed();

            if (_disguiseButton.ConsumePress() && !MenuOpen) OnDisguisePressed();

            if (_toast.text.Length > 0 && Time.unscaledTime > _toastUntil) _toast.text = string.Empty;

            if (_disguise != null)
            {
                bool disguised = _disguise.IsDisguised;
                _disguiseLabel.text = disguised ? "BACK" : "SHIFT";
                _disguiseCooldown.fillAmount = _disguise.IsCoolingDown ? 1f - _disguise.CooldownProgress01 : 0f;
                _rotateL.gameObject.SetActive(disguised);
                _rotateR.gameObject.SetActive(disguised);
            }

            if (_interactor != null)
            {
                var it = _interactor.Current;
                _interactButton.gameObject.SetActive(it != null);
                _interactPrompt.text = it != null ? it.Prompt : string.Empty;
                _interactProgress.fillAmount = _interactor.HoldProgress01;
            }

            if (SelectorOpen) RefreshCopyButton();
        }

        private void OnDisguisePressed()
        {
            if (_disguise == null) return;
            if (_disguise.IsDisguised) { _input.RequestDisguise(0); return; }
            SetSelector(!SelectorOpen);
        }

        private void RefreshCopyButton()
        {
            _aimedId = _disguise != null ? _disguise.GetAimedPropId() : (byte)0;
            var def = _aimedId != 0 ? _disguise.Catalog.Get(_aimedId) : null;
            _copyButton.interactable = def != null;
            _copyLabel.text = def != null ? $"Copy aimed: {def.displayName}" : "Aim at a prop to copy it";
        }

        private void Choose(byte id)
        {
            if (id == 0) return;
            _input.RequestDisguise(id);
            SetSelector(false);
        }

        public void SetSelector(bool open)
        {
            if (_selector == null) return;
            _selector.SetActive(open);
            if (open) RefreshCopyButton();
        }

        public void SetMenu(bool open)
        {
            _menu.SetActive(open);
            if (open) SetSelector(false);
            // Offline prototype pauses; online matches will keep running (Phase 3).
            Time.timeScale = open ? 0f : 1f;
            if (player != null) player.InputEnabled = !open;
            if (!open) ControlSettings.Save();
        }

        public void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _toast.text = message;
            _toastUntil = Time.unscaledTime + 2.2f;
        }

        private void Leave()
        {
            Time.timeScale = 1f;
            ControlSettings.Save();
            SceneManager.LoadScene(titleScene);
        }
    }
}
