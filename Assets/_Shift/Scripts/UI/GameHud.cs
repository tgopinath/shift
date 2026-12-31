using System.Collections.Generic;
using Shift.Core;
using Shift.Audio;
using Shift.Disguise;
using Shift.Economy;
using Shift.Match;
using Shift.Networking;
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
        private ILobbyService _lobby;
        private IMatchView _match;
        private TouchButton _abilityButton, _captureButton;
        private Text _mapWarning, _zoneBanner;
        private Text _abilityLabel, _timer, _roleLine, _spectateLabel, _resultsTitle, _resultsReason, _resultsList, _blindText;
        private Image _abilityCooldown, _captureCooldown;
        private GameObject _blind, _results, _crosshair, _spectateBar, _jumpGo;
        private MatchPhase _lastMatchPhase;
        private readonly List<RectTransform> _layoutControls = new List<RectTransform>();
        private readonly Dictionary<RectTransform, Vector2> _defaultPositions = new Dictionary<RectTransform, Vector2>();
        private GameObject _layoutBar;
        private readonly Dictionary<GameObject, bool> _activeBeforeEdit = new Dictionary<GameObject, bool>();
        private int _lastWarnSecond = -1;
        private int _lastTimerSecond = -1;
        private MatchPhase _lastTimerPhase;
        private readonly List<ResultRow> _resultRows = new List<ResultRow>();
        private GameObject _lobbyPanel;
        private Text _lobbyTitle, _lobbyList, _lobbyStatus, _readyLabel;
        private Button _readyButton, _startButton, _backButton, _hiderPick, _seekerPick;
        private float _nextLobbyRefresh;
        private LobbyPhase _lastPhase;
        private readonly List<LobbyPlayer> _lobbyPlayers = new List<LobbyPlayer>();
        private TouchButton _tauntButton, _paintButton, _shelterButton, _shoveButton;
        private Image _tauntCooldown, _paintCooldown, _shelterCooldown, _shoveCooldown;
        private Text _shelterLabel;
        private IMatchActions _actions;
        private bool _chatBound;
        private GameObject _chatPanel, _chatButton;
        private Text _chatFeed;
        private readonly List<KeyValuePair<string, float>> _chatLines = new List<KeyValuePair<string, float>>();
        private bool _chatDirty;

        public bool SelectorOpen => _selector != null && _selector.activeSelf;
        public bool ChatOpen => _chatPanel != null && _chatPanel.activeSelf;
        /// <summary>Quick-chat lines currently shown (tests).</summary>
        public int ChatLinesShown => _chatLines.Count;
        public bool MenuOpen => _menu != null && _menu.activeSelf;
        public TouchInputSource Input => _input;

        public void Bind(PlayerRoot p) => player = p;

        private void Awake()
        {
            _input = GetComponent<TouchInputSource>();
            Build();
        }

        private void OnApplicationPause(bool paused)
        {
            // Offline, going to the background opens the menu so the player comes back to a paused game.
            if (paused && !SessionMode.IsOnline && !MenuOpen && !LayoutEditing) SetMenu(true);
        }

        private void Start()
        {
            // Keep the screen awake while a session is running; menus follow the phone's setting.
            Screen.sleepTimeout = SessionMode.IsOnline ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
            FrameRateGovernor.Lowered += OnGraphicsLowered;
            if (SessionMode.IsOnline)
            {
                // The network layer attaches the local player when it spawns.
                Services.TryGet(out _lobby);
                Services.TryGet(out _match);
                BuildLobbyPanel();
                return;
            }
            if (player == null) player = FindAnyObjectByType<PlayerRoot>();
            if (player != null) AttachPlayer(player);
        }

        /// <summary>Binds the HUD to a player (offline at start, online when the local player spawns).</summary>
        public void AttachPlayer(PlayerRoot p)
        {
            if (player != null) player.Feedback -= ShowToast;
            player = p;
            if (player == null) return;
            if (!SessionMode.IsOnline)
            {
                player.SetInputSource(_input);
                // Offline: wear the equipped cosmetics (online, the network layer syncs them for everyone).
                if (Services.TryGet<IProgressionService>(out var prog))
                {
                    var c = player.GetComponent<CosmeticApplier>() ?? player.gameObject.AddComponent<CosmeticApplier>();
                    c.Apply(prog.Profile.EquippedColor, prog.Profile.EquippedHat, prog.Profile.EquippedTrail);
                }
            }
            player.Feedback += ShowToast;
            _disguise = player.GetComponent<DisguiseController>();
            _interactor = player.GetComponent<Interactor>();
            if (_selector != null) Destroy(_selector);
            BuildSelector();
        }

        private void OnDestroy()
        {
            if (player != null) player.Feedback -= ShowToast;
            if (_actions != null && _chatBound) _actions.ChatReceived -= OnChat;
            LayoutDraggable.Editing = false;
            FrameRateGovernor.Lowered -= OnGraphicsLowered;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
            Time.timeScale = 1f;
        }

        private void OnGraphicsLowered(GraphicsTier tier) => ShowToast($"Graphics set to {tier} to keep things smooth");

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
            _abilityButton = UiFactory.ActionButton("Ability", safe, br, new Vector2(-640, 170), 150, "ABILITY", out _abilityLabel, out _abilityCooldown);
            _abilityLabel.fontSize = 24;
            _captureButton = UiFactory.ActionButton("Capture", safe, br, new Vector2(-430, 150), 170, "CATCH", out _, out _captureCooldown);
            _input.ability = _abilityButton;
            _input.capture = _captureButton;
            _abilityButton.gameObject.SetActive(false);
            _captureButton.gameObject.SetActive(false);
            // Hider extras: taunt (reveals you briefly for points) and paint-to-blend.
            _tauntButton = UiFactory.ActionButton("Taunt", safe, br, new Vector2(-700, 420), 120, "TAUNT", out var tauntLabel, out _tauntCooldown);
            tauntLabel.fontSize = 24;
            _paintButton = UiFactory.ActionButton("Paint", safe, br, new Vector2(-820, 190), 130, "PAINT", out var paintLabel, out _paintCooldown);
            paintLabel.fontSize = 26;
            _tauntButton.gameObject.SetActive(false);
            _paintButton.gameObject.SetActive(false);
            // Hider: stack props into a shelter (limited charges). Seeker: shove what's in front.
            _shelterButton = UiFactory.ActionButton("Shelter", safe, br, new Vector2(-540, 520), 130, "BUILD", out _shelterLabel, out _shelterCooldown);
            _shelterLabel.fontSize = 24;
            _shoveButton = UiFactory.ActionButton("Shove", safe, br, new Vector2(-660, 400), 140, "SHOVE", out var shoveLabel, out _shoveCooldown);
            shoveLabel.fontSize = 26;
            _shelterButton.gameObject.SetActive(false);
            _shoveButton.gameObject.SetActive(false);
            _jumpGo = _input.jump.gameObject;
            foreach (var b in new[] { _input.jump, _disguiseButton, _interactButton, _rotateL, _rotateR, _abilityButton, _captureButton, _tauntButton, _paintButton, _shelterButton, _shoveButton })
            {
                b.gameObject.AddComponent<LayoutDraggable>();
                if (ControlLayout.TryGet(b.name, out var saved)) ((RectTransform)b.transform).anchoredPosition = saved;
                _layoutControls.Add((RectTransform)b.transform);
            }
            BuildLayoutBar(safe);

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

            BuildMatchHud(canvasGo.transform, safe);
            BuildChat(safe);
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
            var panel = UiFactory.Rect("Panel", dim, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 1000));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(800, 90));
            UiFactory.Label(titleRt, SessionMode.IsOnline ? "Menu" : "Paused", UiTheme.FontTitle, UiTheme.Amber);

            UiFactory.MenuButton("Resume", panel, new Vector2(0, 290), new Vector2(600, 100), "Resume", () => SetMenu(false), UiTheme.Orange);

            var sensRt = UiFactory.Rect("SensLabel", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 190), new Vector2(700, 50));
            var sensLabel = UiFactory.Label(sensRt, "", UiTheme.FontBody, UiTheme.Text);
            void RefreshSens() => sensLabel.text = $"Look sensitivity  {ControlSettings.LookSensitivity:0.0}×";
            RefreshSens();
            UiFactory.Slider("Sensitivity", panel, new Vector2(0, 135), new Vector2(640, 36),
                ControlSettings.MinSensitivity, ControlSettings.MaxSensitivity, ControlSettings.LookSensitivity,
                v => { ControlSettings.LookSensitivity = v; RefreshSens(); });

            var volRt = UiFactory.Rect("VolumeLabel", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 65), new Vector2(700, 50));
            var volLabel = UiFactory.Label(volRt, "", UiTheme.FontBody, UiTheme.Text);
            void RefreshVol() => volLabel.text = $"Volume  {Mathf.RoundToInt(AudioPrefs.MasterVolume * 100)}%";
            RefreshVol();
            UiFactory.Slider("Volume", panel, new Vector2(0, 10), new Vector2(640, 36), 0f, 1f, AudioPrefs.MasterVolume,
                v => { AudioPrefs.MasterVolume = v; RefreshVol(); });

            Button invert = null, vibrate = null;
            invert = UiFactory.MenuButton("InvertY", panel, new Vector2(0, -90), new Vector2(600, 90), "", () =>
            {
                ControlSettings.InvertY = !ControlSettings.InvertY;
                invert.GetComponentInChildren<Text>().text = InvertText();
            }, UiTheme.Purple);
            invert.GetComponentInChildren<Text>().text = InvertText();
            vibrate = UiFactory.MenuButton("Vibration", panel, new Vector2(0, -200), new Vector2(600, 90), "", () =>
            {
                ControlSettings.Vibration = !ControlSettings.Vibration;
                vibrate.GetComponentInChildren<Text>().text = VibrationText();
            }, UiTheme.Purple);
            vibrate.GetComponentInChildren<Text>().text = VibrationText();

            UiFactory.MenuButton("EditLayout", panel, new Vector2(0, -300), new Vector2(600, 80), "Edit button layout", () => SetLayoutEditing(true), UiTheme.Purple);
            UiFactory.MenuButton("Leave", panel, new Vector2(0, -400), new Vector2(600, 90), SessionMode.IsOnline ? "Leave room" : "Leave to title", Leave, new Color(0.55f, 0.18f, 0.3f));
            return dim;
        }

        private static string InvertText() => "Invert look: " + (ControlSettings.InvertY ? "On" : "Off");
        private static string VibrationText() => "Vibration: " + (ControlSettings.Vibration ? "On" : "Off");

        // ---------- behaviour ----------

        private void Update()
        {
            _smoothedDt = Mathf.Lerp(_smoothedDt, Time.unscaledDeltaTime, 0.05f);
            if (_fps.gameObject.activeSelf && Time.frameCount % 15 == 0) _fps.text = $"{1f / _smoothedDt:0} fps";

            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SetMenu(!MenuOpen);
            if (kb != null && kb.fKey.wasPressedThisFrame && !MenuOpen) OnDisguisePressed();

            if (_disguiseButton.ConsumePress() && !MenuOpen) OnDisguisePressed();
            BindMatchServices();
            if (_tauntButton.ConsumePress() && !MenuOpen) _actions?.Taunt();
            if (_paintButton.ConsumePress() && !MenuOpen) _actions?.Paint();
            if (_shelterButton.ConsumePress() && !MenuOpen) _actions?.BuildShelter();
            if (_shoveButton.ConsumePress() && !MenuOpen) _actions?.Shove();
            if (kb != null && !MenuOpen && _actions != null)
            {
                if (kb.tKey.wasPressedThisFrame && _actions.CanTaunt) _actions.Taunt();
                if (kb.pKey.wasPressedThisFrame && _actions.CanPaint) _actions.Paint();
                if (kb.bKey.wasPressedThisFrame && _actions.CanBuildShelter) _actions.BuildShelter();
                if (kb.vKey.wasPressedThisFrame && _actions.CanShove) _actions.Shove();
            }
            UpdateChat();

            if (_toast.text.Length > 0 && Time.unscaledTime > _toastUntil) _toast.text = string.Empty;

            if (_disguise != null)
            {
                bool disguised = _disguise.IsDisguised;
                _disguiseLabel.text = disguised ? "BACK" : "SHIFT";
                _disguiseCooldown.fillAmount = _disguise.IsCoolingDown ? 1f - _disguise.CooldownProgress01 : 0f;
                _rotateL.gameObject.SetActive(disguised);
                _rotateR.gameObject.SetActive(disguised);
            }
            UpdateMatchHud();

            if (_interactor != null)
            {
                var it = _interactor.Current;
                _interactButton.gameObject.SetActive(it != null);
                _interactPrompt.text = it != null ? it.Prompt : string.Empty;
                _interactProgress.fillAmount = _interactor.HoldProgress01;
            }


            if (SelectorOpen) RefreshCopyButton();
            if (_lobbyPanel != null && Time.unscaledTime >= _nextLobbyRefresh) RefreshLobby();
        }

        // ---------- layout editor ----------

        private void BuildLayoutBar(Transform safe)
        {
            var bar = UiFactory.Rect("LayoutBar", safe, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(1100, 120));
            UiFactory.Image(bar, UiTheme.NavyPanel, UiSprites.Rounded);
            var hint = UiFactory.Rect("Hint", bar, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30, 0), new Vector2(560, 100));
            UiFactory.Label(hint, "Drag the buttons where your thumbs like them", 30, UiTheme.Text, TextAnchor.MiddleLeft, FontStyle.Normal);
            var reset = UiFactory.MenuButton("Reset", bar, Vector2.zero, new Vector2(200, 90), "Reset", ResetLayout, UiTheme.Purple);
            ((RectTransform)reset.transform).anchoredPosition = new Vector2(190, 0);
            var done = UiFactory.MenuButton("Done", bar, Vector2.zero, new Vector2(200, 90), "Done", () => SetLayoutEditing(false), UiTheme.Orange);
            ((RectTransform)done.transform).anchoredPosition = new Vector2(420, 0);
            _layoutBar = bar.gameObject;
            _layoutBar.SetActive(false);
        }

        public bool LayoutEditing => LayoutDraggable.Editing;

        public void SetLayoutEditing(bool on)
        {
            if (on)
            {
                SetMenu(false);
                SetSelector(false);
                _activeBeforeEdit.Clear();
                foreach (var c in _layoutControls)
                {
                    if (!_defaultPositions.ContainsKey(c)) _defaultPositions[c] = DefaultPosition(c);
                    _activeBeforeEdit[c.gameObject] = c.gameObject.activeSelf;
                    c.gameObject.SetActive(true); // show every control so all can be placed
                }
            }
            else
            {
                foreach (var c in _layoutControls)
                {
                    ControlLayout.Set(c.name, c.anchoredPosition);
                    if (_activeBeforeEdit.TryGetValue(c.gameObject, out var was)) c.gameObject.SetActive(was);
                }
                ControlSettings.Save();
            }
            LayoutDraggable.Editing = on;
            _layoutBar.SetActive(on);
            if (!SessionMode.IsOnline)
            {
                Time.timeScale = on ? 0f : 1f;
                if (player != null) player.InputEnabled = !on;
            }
        }

        private static readonly Dictionary<string, Vector2> Defaults = new Dictionary<string, Vector2>
        {
            { "Jump", new Vector2(-190, 190) }, { "Disguise", new Vector2(-430, 150) }, { "Interact", new Vector2(-200, 440) },
            { "RotateLeft", new Vector2(-560, 330) }, { "RotateRight", new Vector2(-400, 350) },
            { "Ability", new Vector2(-640, 170) }, { "Capture", new Vector2(-430, 150) },
            { "Taunt", new Vector2(-700, 420) }, { "Paint", new Vector2(-820, 190) },
            { "Shelter", new Vector2(-540, 520) }, { "Shove", new Vector2(-660, 400) },
        };

        private static Vector2 DefaultPosition(RectTransform c) => Defaults.TryGetValue(c.name, out var p) ? p : c.anchoredPosition;

        private void ResetLayout()
        {
            ControlLayout.Reset();
            foreach (var c in _layoutControls) c.anchoredPosition = DefaultPosition(c);
        }

        // ---------- match HUD ----------

        private void BuildMatchHud(Transform canvas, Transform safe)
        {
            var top = new Vector2(0.5f, 1f);
            var timerRt = UiFactory.Rect("Timer", safe, top, top, top, new Vector2(0, -20), new Vector2(520, 80));
            _timer = UiFactory.Label(timerRt, "", 56, UiTheme.Text);
            _timer.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);
            var roleRt = UiFactory.Rect("Role", safe, top, top, top, new Vector2(0, -96), new Vector2(900, 50));
            _roleLine = UiFactory.Label(roleRt, "", 30, UiTheme.TextDim, TextAnchor.MiddleCenter, FontStyle.Normal);
            _roleLine.supportRichText = true;
            // Move the toast below the timer.
            ((RectTransform)_toast.transform.parent).anchoredPosition = new Vector2(0, -150);

            var warnRt = UiFactory.Rect("MapWarning", safe, top, top, top, new Vector2(0, -210), new Vector2(1000, 60));
            _mapWarning = UiFactory.Label(warnRt, "", 40, UiTheme.Amber);
            _mapWarning.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
            var zoneRt = UiFactory.Rect("RestrictedZone", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 170), new Vector2(1000, 60));
            _zoneBanner = UiFactory.Label(zoneRt, "", 34, UiTheme.Danger);
            _zoneBanner.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            var cross = UiFactory.Rect("Crosshair", safe, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26, 26));
            UiFactory.Image(cross, new Color(1f, 1f, 1f, 0.85f), UiSprites.Circle, false);
            var dot = UiFactory.Rect("Dot", cross, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 12));
            UiFactory.Image(dot, UiTheme.Orange, UiSprites.Circle, false);
            _crosshair = cross.gameObject;
            _crosshair.SetActive(false);

            // Seeker blindfold during the hiding phase (full screen, above the world, below menus).
            var blind = UiFactory.Stretch("Blindfold", canvas);
            UiFactory.Image(blind, new Color(0.02f, 0.02f, 0.06f, 0.97f), null, false);
            _blindText = UiFactory.Label(blind, "", 56, UiTheme.Amber);
            _blind = blind.gameObject;
            _blind.SetActive(false);
            blind.SetSiblingIndex(1); // above the look area, below the safe-area controls

            var spec = UiFactory.Rect("Spectate", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(900, 110));
            UiFactory.Image(spec, UiTheme.NavyPanel, UiSprites.Rounded);
            _spectateLabel = UiFactory.Label(spec, "", 34, UiTheme.Text);
            var specBtn = spec.gameObject.AddComponent<Button>();
            specBtn.onClick.AddListener(() => _match?.SpectateNext());
            _spectateBar = spec.gameObject;
            _spectateBar.SetActive(false);

            var res = UiFactory.Rect("Results", safe, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100, 760));
            UiFactory.Image(res, UiTheme.NavyPanel, UiSprites.Rounded);
            var rt1 = UiFactory.Rect("Outcome", res, top, top, top, new Vector2(0, -30), new Vector2(1000, 110));
            _resultsTitle = UiFactory.Label(rt1, "", 84, UiTheme.Amber);
            var rt2 = UiFactory.Rect("Reason", res, top, top, top, new Vector2(0, -140), new Vector2(1000, 120));
            _resultsReason = UiFactory.Label(rt2, "", 36, UiTheme.Text, TextAnchor.MiddleCenter, FontStyle.Normal);
            var rt3 = UiFactory.Rect("Rows", res, top, top, top, new Vector2(0, -290), new Vector2(900, 440));
            _resultsList = UiFactory.Label(rt3, "", 32, UiTheme.Text, TextAnchor.UpperLeft, FontStyle.Normal);
            _resultsList.supportRichText = true;
            _results = res.gameObject;
            _results.SetActive(false);
        }

        private void UpdateMatchHud()
        {
            if (_match == null || !_match.InMatch)
            {
                if (_timer.text.Length > 0) { _timer.text = string.Empty; _roleLine.text = string.Empty; _mapWarning.text = string.Empty; _zoneBanner.text = string.Empty; }
                SetMatchControls(Team.None, false, MatchPhase.NotStarted);
                _blind.SetActive(false);
                _results.SetActive(false);
                _spectateBar.SetActive(false);
                _lastMatchPhase = MatchPhase.NotStarted;
                return;
            }

            var phase = _match.Phase;
            var team = _match.LocalTeam;
            bool isOut = _match.LocalCaptured || _match.LocalEscaped;
            int shownSecond = Mathf.CeilToInt(_match.SecondsLeft);
            if (shownSecond != _lastTimerSecond || phase != _lastTimerPhase)
            {
                _timer.text = phase == MatchPhase.Results ? string.Empty : $"{MatchText.PhaseLabel(phase)}  {MatchText.Clock(_match.SecondsLeft)}";
                _lastTimerSecond = shownSecond;
                _lastTimerPhase = phase;
            }
            _timer.color = phase == MatchPhase.Escape ? UiTheme.Orange : UiTheme.Text;
            string roleColor = team == Team.Seeker ? "#FF7A3D" : "#7FE3B0";
            _roleLine.text = phase == MatchPhase.Results ? string.Empty
                : $"<color={roleColor}>{(team == Team.Seeker ? "SEEKER" : "HIDER")}</color>   ·   {_match.HidersLeft} of {_match.HidersTotal} hiders left"
                  + (_match.ShrinesTotal > 0 ? $"   ·   shrines {_match.ShrinesLit}/{_match.ShrinesTotal}" : "");

            float warn = _match.MapWarningSeconds;
            _mapWarning.text = warn >= 0f ? $"The market shifts in {Mathf.CeilToInt(warn)}…" : string.Empty;
            int warnSecond = warn >= 0f ? Mathf.CeilToInt(warn) : -1;
            if (warnSecond != _lastWarnSecond && warnSecond > 0) ProceduralSfx.Play2D(ProceduralSfx.Warning, 0.6f);
            _lastWarnSecond = warnSecond;
            _zoneBanner.text = team == Team.Hider && _match.LocalInRestrictedZone ? "Restricted area: scanners can sense you here" : string.Empty;

            bool blind = team == Team.Seeker && phase == MatchPhase.Hiding;
            _blind.SetActive(blind);
            if (blind) _blindText.text = $"Hiders are hiding…\n{MatchText.Clock(_match.SecondsLeft)}";

            SetMatchControls(team, !isOut && phase != MatchPhase.Results, phase);

            _spectateBar.SetActive(isOut && phase != MatchPhase.Results);
            if (isOut) _spectateLabel.text = (_match.LocalEscaped ? "You escaped! " : "You were caught. ") +
                (string.IsNullOrEmpty(_match.SpectatingName) ? "Watching…" : $"Watching {_match.SpectatingName} · tap to switch");

            if (team == Team.Seeker)
            {
                _captureCooldown.fillAmount = 1f - _match.CaptureReady01;
            }
            _abilityLabel.text = string.IsNullOrEmpty(_match.AbilityName) ? "ABILITY" : _match.AbilityName.ToUpperInvariant().Replace(" ", "\n");
            _abilityCooldown.fillAmount = 1f - _match.AbilityReady01;

            if (phase != _lastMatchPhase)
            {
                if (phase == MatchPhase.Hiding) ShowToast(team == Team.Seeker ? "You are a SEEKER. Wait…" : "You are a HIDER. Hide!");
                else if (phase == MatchPhase.Hunting) { ShowToast(team == Team.Seeker ? "Go find them!" : "The seekers are coming"); ProceduralSfx.Play2D(ProceduralSfx.Horn, 0.8f); }
                else if (phase == MatchPhase.Escape) { ShowToast("The gate is OPEN. Escape north!"); ProceduralSfx.Play2D(ProceduralSfx.Horn, 0.9f); }
                else if (phase == MatchPhase.Results)
                {
                    bool won = (_match.Outcome == MatchOutcome.HidersWin && team == Team.Hider) || (_match.Outcome == MatchOutcome.SeekersWin && team == Team.Seeker);
                    ProceduralSfx.Play2D(won ? ProceduralSfx.Victory : ProceduralSfx.Defeat, 0.9f);
                }
                ControlSettings.Buzz();
                _lastMatchPhase = phase;
            }

            _results.SetActive(phase == MatchPhase.Results);
            if (phase == MatchPhase.Results) RefreshResults();
        }

        private void SetMatchControls(Team team, bool active, MatchPhase phase)
        {
            if (LayoutEditing) return; // every control stays visible while it's being placed
            bool seeker = team == Team.Seeker;
            bool taunt = active && _actions != null && _actions.CanTaunt;
            bool paint = active && _actions != null && _actions.CanPaint;
            _tauntButton.gameObject.SetActive(taunt);
            _paintButton.gameObject.SetActive(paint);
            if (taunt) _tauntCooldown.fillAmount = 1f - _actions.TauntReady01;
            if (paint) _paintCooldown.fillAmount = 1f - _actions.PaintReady01;
            bool shelter = active && _actions != null && _actions.CanBuildShelter;
            bool shove = active && _actions != null && _actions.CanShove;
            _shelterButton.gameObject.SetActive(shelter);
            _shoveButton.gameObject.SetActive(shove);
            if (shelter)
            {
                _shelterCooldown.fillAmount = 1f - _actions.ShelterReady01;
                _shelterLabel.text = $"BUILD\n{_actions.ShelterCharges}";
            }
            if (shove) _shoveCooldown.fillAmount = 1f - _actions.ShoveReady01;
            bool hider = team == Team.Hider || team == Team.None;
            _disguiseButton.gameObject.SetActive(active ? hider : team == Team.None);
            _captureButton.gameObject.SetActive(active && seeker && phase != MatchPhase.Hiding);
            _abilityButton.gameObject.SetActive(active && team != Team.None && !(seeker && phase == MatchPhase.Hiding));
            _crosshair.SetActive(active && seeker && phase != MatchPhase.Hiding);
            _jumpGo.SetActive(active || team == Team.None);
            if (!active && team != Team.None) { _rotateL.gameObject.SetActive(false); _rotateR.gameObject.SetActive(false); }
        }

        private void RefreshResults()
        {
            _resultsTitle.text = MatchText.Outcome(_match.Outcome);
            _resultsTitle.color = _match.Outcome == MatchOutcome.HidersWin ? new Color(0.5f, 0.9f, 0.7f) : UiTheme.Orange;
            string reward = string.IsNullOrEmpty(_match.LastRewardText) ? "" : $"\n<color=#FFB547>{_match.LastRewardText}</color>";
            string next = SessionMode.IsOnline ? "Back to the lobby in" : "Next round in";
            _resultsReason.text = MatchText.Reason(_match.Reason) + reward + $"\n<size=26>{next} {Mathf.CeilToInt(_match.SecondsLeft)} s</size>";
            _resultsReason.supportRichText = true;
            _match.GetResults(_resultRows);
            var sb = new System.Text.StringBuilder();
            foreach (var r in _resultRows)
            {
                string fate = r.Team == Team.Seeker ? $"caught {r.Captures}" : r.Escaped ? "<color=#7FE3B0>escaped</color>" : r.Captured ? "<color=#FF7A3D>caught</color>" : "survived";
                string team = r.Team == Team.Seeker ? "<color=#FF7A3D>Seeker</color>" : "<color=#7FE3B0>Hider</color>";
                sb.Append(r.IsLocal ? "<b>" : "").Append(r.Name).Append(r.IsLocal ? " (you)</b>" : "").Append("   ").Append(team).Append("   ").Append(fate).Append('\n');
            }
            _resultsList.text = sb.ToString();
        }

        // ---------- quick chat ----------

        /// <summary>Finds the match view and actions: the solo match offline, the network services online.</summary>
        private void BindMatchServices()
        {
            if (!SessionMode.IsOnline)
            {
                if (_match == null && LocalMatch.View != null) _match = LocalMatch.View;
                if (_actions == null && LocalMatch.Actions != null) _actions = LocalMatch.Actions;
            }
            else if (_actions == null) Services.TryGet(out _actions);
            if (_actions != null && !_chatBound)
            {
                _actions.ChatReceived += OnChat;
                _chatBound = true;
            }
        }

        private void BuildChat(Transform safe)
        {
            var corner = Vector2.one;
            var btn = UiFactory.Rect("ChatButton", safe, corner, corner, new Vector2(0.5f, 0.5f), new Vector2(-90, -140), new Vector2(120, 100));
            var img = UiFactory.Image(btn, UiTheme.ButtonIdle, UiSprites.Rounded);
            var b = btn.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => SetChat(!ChatOpen));
            UiFactory.Label(btn, "CHAT", 30, UiTheme.Text);
            _chatButton = btn.gameObject;
            _chatButton.SetActive(false);

            var panel = UiFactory.Rect("ChatPanel", safe, corner, corner, corner, new Vector2(-30, -200), new Vector2(780, 600));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var title = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(740, 56));
            UiFactory.Label(title, "Quick chat", 38, UiTheme.Amber);
            int phrase = 0, sticker = 0;
            foreach (var e in QuickChat.All)
            {
                byte id = e.Id;
                if (!e.IsSticker)
                {
                    int col = phrase % 2, row = phrase / 2;
                    var pb = UiFactory.MenuButton("Say" + id, panel, new Vector2(-185 + col * 370, 190 - row * 72), new Vector2(355, 64), e.Text, () => Say(id), UiTheme.Purple);
                    pb.GetComponentInChildren<Text>().fontSize = 26;
                    phrase++;
                }
                else
                {
                    var sb = UiFactory.MenuButton("Sticker" + id, panel, new Vector2(-312 + sticker * 125, -222), new Vector2(112, 92), e.Text, () => Say(id), e.Color);
                    sb.GetComponentInChildren<Text>().fontSize = 34;
                    sticker++;
                }
            }
            _chatPanel = panel.gameObject;
            _chatPanel.SetActive(false);

            var feed = UiFactory.Rect("ChatFeed", safe, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40, 170), new Vector2(760, 250));
            _chatFeed = UiFactory.Label(feed, "", 30, UiTheme.Text, TextAnchor.LowerLeft, FontStyle.Normal);
            _chatFeed.supportRichText = true;
            _chatFeed.raycastTarget = false; // never block the look area
            _chatFeed.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.75f);
        }

        public void SetChat(bool open)
        {
            if (_chatPanel == null) return;
            _chatPanel.SetActive(open);
            if (open) SetSelector(false);
        }

        private void Say(byte id)
        {
            _actions?.SendChat(id);
            SetChat(false);
        }

        private void OnChat(ChatLine line)
        {
            if (!QuickChat.TryGet(line.MessageId, out var e)) return;
            string who = line.SenderTeam == Team.Seeker ? "#FF7A3D" : line.SenderTeam == Team.Hider ? "#7FE3B0" : "#C9C2E8";
            string name = (line.IsLocal ? "You" : line.Sender) ?? "?";
            string body = e.IsSticker
                ? $"<size=40><b><color=#{ColorUtility.ToHtmlStringRGB(e.Color)}>{e.Text}</color></b></size>"
                : e.Text;
            _chatLines.Add(new KeyValuePair<string, float>($"<color={who}><b>{name}</b></color>  {body}", Time.unscaledTime + 7f));
            while (_chatLines.Count > 4) _chatLines.RemoveAt(0);
            _chatDirty = true;
            ProceduralSfx.Play2D(ProceduralSfx.Pop, 0.5f);
        }

        private void UpdateChat()
        {
            bool available = _actions != null && (SessionMode.IsOnline || (_match != null && _match.InMatch));
            if (_chatButton.activeSelf != available) _chatButton.SetActive(available && !LayoutEditing);
            if (!available && ChatOpen) SetChat(false);
            for (int i = _chatLines.Count - 1; i >= 0; i--)
                if (Time.unscaledTime > _chatLines[i].Value) { _chatLines.RemoveAt(i); _chatDirty = true; }
            if (!_chatDirty) return;
            _chatDirty = false;
            var sb = new System.Text.StringBuilder();
            foreach (var l in _chatLines) sb.Append(l.Key).Append('\n');
            _chatFeed.text = sb.ToString();
        }

        // ---------- online lobby ----------

        private void BuildLobbyPanel()
        {
            var safe = transform.Find("HudCanvas/SafeArea");
            var panel = UiFactory.Rect("LobbyPanel", safe, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(170, -30), new Vector2(560, 760));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(520, 70));
            _lobbyTitle = UiFactory.Label(titleRt, "Room", 44, UiTheme.Amber);
            var listRt = UiFactory.Rect("Players", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -96), new Vector2(500, 300));
            _lobbyList = UiFactory.Label(listRt, "", 30, UiTheme.Text, TextAnchor.UpperLeft, FontStyle.Normal);
            _hiderPick = UiFactory.MenuButton("HiderAbility", panel, Vector2.zero, new Vector2(500, 64), "", () => { _lobby?.CycleLocalAbility(Team.Hider); _nextLobbyRefresh = 0f; }, new Color(0.2f, 0.45f, 0.38f));
            Anchor(_hiderPick, new Vector2(0, 340));
            _seekerPick = UiFactory.MenuButton("SeekerAbility", panel, Vector2.zero, new Vector2(500, 64), "", () => { _lobby?.CycleLocalAbility(Team.Seeker); _nextLobbyRefresh = 0f; }, new Color(0.5f, 0.25f, 0.18f));
            Anchor(_seekerPick, new Vector2(0, 264));
            foreach (var t in new[] { _hiderPick, _seekerPick }) t.GetComponentInChildren<Text>().fontSize = 26;
            _lobbyList.supportRichText = true;
            var statusRt = UiFactory.Rect("Status", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(520, 50));
            _lobbyStatus = UiFactory.Label(statusRt, "", 26, UiTheme.TextDim, TextAnchor.MiddleCenter, FontStyle.Normal);

            _readyButton = UiFactory.MenuButton("Ready", panel, Vector2.zero, new Vector2(240, 90), "Ready", ToggleReady, UiTheme.Purple);
            Anchor(_readyButton, new Vector2(-130, 90));
            _readyLabel = _readyButton.GetComponentInChildren<Text>();
            _startButton = UiFactory.MenuButton("Start", panel, Vector2.zero, new Vector2(240, 90), "Start", () => _lobby?.StartMatch(), UiTheme.Orange);
            Anchor(_startButton, new Vector2(130, 90));
            _backButton = UiFactory.MenuButton("BackToLobby", panel, Vector2.zero, new Vector2(500, 90), "Back to lobby", () => _lobby?.ReturnToLobby(), UiTheme.Purple);
            Anchor(_backButton, new Vector2(0, 90));
            _lobbyPanel = panel.gameObject;
            if (Services.TryGet(out _votes)) BuildVotePanel(safe);
            RefreshLobby();
        }

        // ---------- online lobby: next-map vote ----------

        private IMapVoteService _votes;
        private GameObject _votePanel;
        private Text _voteStatus;
        private readonly List<(MapInfo map, Button button, Text label)> _voteRows = new List<(MapInfo, Button, Text)>();
        private readonly List<byte> _voteList = new List<byte>();
        private readonly int[] _voteCounts = new int[MapCatalog.Count];

        /// <summary>Beside the lobby list: one row per map. Tap to vote (tap again to clear).</summary>
        private void BuildVotePanel(Transform safe)
        {
            int n = MapCatalog.Count;
            float h = 96 + n * 78 + 70;
            var panel = UiFactory.Rect("MapVotePanel", safe, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(750, -30), new Vector2(520, h));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(480, 64));
            UiFactory.Label(titleRt, "Vote: next map", 38, UiTheme.Amber);
            for (int i = 0; i < n; i++)
            {
                var map = MapCatalog.All[i];
                var b = UiFactory.MenuButton("Vote_" + map.Scene, panel, Vector2.zero, new Vector2(480, 68), "", () =>
                {
                    if (_votes == null) return;
                    _votes.Vote(_votes.LocalVote == map.Id ? (byte)0 : map.Id);
                    _nextLobbyRefresh = 0f;
                }, UiTheme.ButtonIdle);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0, -116 - i * 78);
                var label = b.GetComponentInChildren<Text>();
                label.fontSize = 26;
                label.supportRichText = true;
                _voteRows.Add((map, b, label));
            }
            var statusRt = UiFactory.Rect("Status", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 12), new Vector2(490, 56));
            _voteStatus = UiFactory.Label(statusRt, "", 24, UiTheme.TextDim, TextAnchor.MiddleCenter, FontStyle.Normal);
            _votePanel = panel.gameObject;
        }

        /// <summary>Updates the vote rows; returns true when the host's Start would move the room to another map.</summary>
        private bool RefreshVotes(bool lobby)
        {
            if (_votePanel == null) return false;
            _votePanel.SetActive(lobby && _votes.VotingAvailable);
            if (!_votePanel.activeSelf) return false;
            _votes.GetVotes(_voteList);
            MapVote.Count(_voteList, _voteCounts);
            byte current = _votes.CurrentMap, mine = _votes.LocalVote, next = _votes.PreviewNext(false);
            for (int i = 0; i < _voteRows.Count; i++)
            {
                var (map, button, label) = _voteRows[i];
                int c = i < _voteCounts.Length ? _voteCounts[i] : 0;
                string tag = map.Id == current ? "  <color=#9A93B8>(now)</color>" : "";
                string count = c == 0 ? "" : $"   <color=#FFC24A>{c} vote{(c == 1 ? "" : "s")}</color>";
                label.text = (map.Id == mine ? "> " : "") + map.DisplayName + tag + count;
                button.image.color = map.Id == mine ? new Color(0.36f, 0.28f, 0.6f) : UiTheme.ButtonIdle;
            }
            bool moving = next != 0 && next != current;
            var nextMap = MapCatalog.Get(next);
            _voteStatus.text = moving
                ? (_lobby != null && _lobby.IsHost ? $"Start moves the room to {nextMap.DisplayName}" : $"Most votes: {nextMap.DisplayName}")
                : (_votes.Rotates ? "No votes: the room rotates maps after each match" : "Tap a map to vote");
            return moving && _lobby != null && _lobby.IsHost;
        }

        private static void Anchor(Button b, Vector2 posFromBottom)
        {
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.anchoredPosition = posFromBottom;
        }

        private void ToggleReady()
        {
            if (_lobby == null) return;
            _lobby.SetLocalReady(!_lobby.LocalReady);
            _nextLobbyRefresh = 0f;
        }

        private void RefreshLobby()
        {
            _nextLobbyRefresh = Time.unscaledTime + 0.25f;
            if (_lobby == null || !_lobby.InSession) { _lobbyStatus.text = "Connecting…"; return; }

            _lobby.GetPlayers(_lobbyPlayers);
            var phase = _lobby.Phase;
            _lobbyTitle.text = string.IsNullOrEmpty(_lobby.RoomCode) ? "Public match" : "Room  " + _lobby.RoomCode;

            var sb = new System.Text.StringBuilder();
            foreach (var p in _lobbyPlayers)
            {
                string mark = phase == LobbyPhase.TeamsAssigned
                    ? (p.Team == Team.Seeker ? "<color=#FF7A3D>SEEKER</color>" : "<color=#7FE3B0>HIDER</color>")
                    : (p.Ready ? "<color=#7FE3B0>ready</color>" : "<color=#9A93B8>…</color>");
                string who = p.Name + (p.IsLocal ? " (you)" : "") + (p.IsHost ? " (host)" : "");
                sb.Append(who).Append("   ").Append(mark).Append('\n');
            }
            _lobbyList.text = sb.ToString();

            bool lobby = phase == LobbyPhase.Lobby;
            _lobbyPanel.SetActive(lobby);
            _hiderPick.GetComponentInChildren<Text>().text = "As hider: " + _lobby.LocalAbilityName(Team.Hider) + "  >";
            _seekerPick.GetComponentInChildren<Text>().text = "As seeker: " + _lobby.LocalAbilityName(Team.Seeker) + "  >";
            _readyButton.gameObject.SetActive(lobby);
            _readyLabel.text = _lobby.LocalReady ? "Not ready" : "Ready";
            _startButton.gameObject.SetActive(lobby && _lobby.IsHost);
            _backButton.gameObject.SetActive(!lobby && _lobby.IsHost);
            bool moveMap = RefreshVotes(lobby);
            if (lobby)
            {
                bool can = _lobby.CanStart(out var reason);
                _startButton.interactable = can || moveMap; // moving to the voted map doesn't need everyone ready
                _startButton.GetComponentInChildren<Text>().text = moveMap ? "Go to map" : "Start";
                _lobbyStatus.text = _lobby.IsHost ? (moveMap ? "Votes picked another map" : can ? "Everyone's ready. Start when you like." : reason) : "Waiting for the host to start";
                if (!_lobby.IsHost) ((RectTransform)_readyButton.transform).anchoredPosition = new Vector2(0, 90);
            }
            else
            {
                _lobbyStatus.text = _lobby.IsHost ? "Teams are set (match rules arrive in Phase 4)" : "Teams are set";
            }

            if (phase != _lastPhase && phase == LobbyPhase.TeamsAssigned)
            {
                foreach (var p in _lobbyPlayers)
                    if (p.IsLocal) ShowToast(p.Team == Team.Seeker ? "You are a SEEKER" : "You are a HIDER");
            }
            _lastPhase = phase;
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
            if (!SessionMode.IsOnline)
            {
                // Offline the game pauses; online the match keeps running for everyone else.
                Time.timeScale = open ? 0f : 1f;
                if (player != null) player.InputEnabled = !open;
            }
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
            if (SessionMode.IsOnline && Services.TryGet<INetworkService>(out var net))
            {
                _ = net.LeaveAsync(); // the network layer returns to the title screen
                return;
            }
            SceneManager.LoadScene(titleScene);
        }
    }
}
