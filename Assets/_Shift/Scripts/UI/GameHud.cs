using System.Collections.Generic;
using Shift.Core;
using Shift.Disguise;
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
        private GameObject _lobbyPanel;
        private Text _lobbyTitle, _lobbyList, _lobbyStatus, _readyLabel;
        private Button _readyButton, _startButton, _backButton;
        private float _nextLobbyRefresh;
        private LobbyPhase _lastPhase;
        private readonly List<LobbyPlayer> _lobbyPlayers = new List<LobbyPlayer>();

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
            if (SessionMode.IsOnline)
            {
                // The network layer attaches the local player when it spawns.
                Services.TryGet(out _lobby);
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
            if (!SessionMode.IsOnline) player.SetInputSource(_input);
            player.Feedback += ShowToast;
            _disguise = player.GetComponent<DisguiseController>();
            _interactor = player.GetComponent<Interactor>();
            if (_selector != null) Destroy(_selector);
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
            UiFactory.Label(titleRt, SessionMode.IsOnline ? "Menu" : "Paused", UiTheme.FontTitle, UiTheme.Amber);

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

            UiFactory.MenuButton("Leave", panel, new Vector2(0, -300), new Vector2(600, 100), SessionMode.IsOnline ? "Leave room" : "Leave to title", Leave, new Color(0.55f, 0.18f, 0.3f));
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

            if (_interactor != null && !_interactor.enabled)
            {
                _interactButton.gameObject.SetActive(false);
                _interactPrompt.text = string.Empty;
            }

            if (SelectorOpen) RefreshCopyButton();
            if (_lobbyPanel != null && Time.unscaledTime >= _nextLobbyRefresh) RefreshLobby();
        }

        // ---------- online lobby ----------

        private void BuildLobbyPanel()
        {
            var safe = transform.Find("HudCanvas/SafeArea");
            var panel = UiFactory.Rect("LobbyPanel", safe, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(170, -30), new Vector2(560, 640));
            UiFactory.Image(panel, UiTheme.NavyPanel, UiSprites.Rounded);
            var titleRt = UiFactory.Rect("Title", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(520, 70));
            _lobbyTitle = UiFactory.Label(titleRt, "Room", 44, UiTheme.Amber);
            var listRt = UiFactory.Rect("Players", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -96), new Vector2(500, 300));
            _lobbyList = UiFactory.Label(listRt, "", 30, UiTheme.Text, TextAnchor.UpperLeft, FontStyle.Normal);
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
            RefreshLobby();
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
                string who = p.Name + (p.IsLocal ? " (you)" : "") + (p.IsHost ? " ★" : "");
                sb.Append(who).Append("   ").Append(mark).Append('\n');
            }
            _lobbyList.text = sb.ToString();

            bool lobby = phase == LobbyPhase.Lobby;
            _readyButton.gameObject.SetActive(lobby);
            _readyLabel.text = _lobby.LocalReady ? "Not ready" : "Ready";
            _startButton.gameObject.SetActive(lobby && _lobby.IsHost);
            _backButton.gameObject.SetActive(!lobby && _lobby.IsHost);
            if (lobby)
            {
                bool can = _lobby.CanStart(out var reason);
                _startButton.interactable = can;
                _lobbyStatus.text = _lobby.IsHost ? (can ? "Everyone's ready. Start when you like." : reason) : "Waiting for the host to start";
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
