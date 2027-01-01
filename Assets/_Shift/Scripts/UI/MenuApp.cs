using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Shift.Core;
using Shift.Economy;
using Shift.Networking;
using Shift.SaveSystem;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>
    /// Out-of-match screens (brief §12): splash, login, home, play, matchmaking, create room (with map
    /// selection), join room, character, inventory, leaderboard, profile, settings, and the match loading
    /// overlay. One screen is visible at a time; every button does something.
    /// </summary>
    public sealed class MenuApp : MonoBehaviour
    {
        public enum Screen { Splash, Login, Home, Play, Matchmaking, CreateRoom, JoinRoom, Character, Inventory, Leaderboard, Profile, Settings, Loading, Maps }

        private const string OnboardedKey = "shift.onboarded";

        [SerializeField, Tooltip("Unused since v0.9: the map picker (MapCatalog.Selected) decides the scene.")] private string offlineScene = "NightBazaar";
        [SerializeField] private GameObject characterSource;

        private RectTransform _root;
        private readonly Dictionary<Screen, RectTransform> _screens = new Dictionary<Screen, RectTransform>();
        private readonly Stack<Screen> _history = new Stack<Screen>();
        private IProgressionService _progress;
        private CharacterPreview _preview;
        private Text _toast;
        private float _toastUntil;
        private bool _busy, _cancelRequested;
        private int _maxPlayers = 8;

        public Screen Current { get; private set; } = Screen.Splash;
        /// <summary>The splash plays once per app launch, not every time a player returns to the menu.</summary>
        private static bool _splashShown;
        public CharacterPreview Preview => _preview;

        private void Awake()
        {
            Services.TryGet(out _progress);
            var canvas = GetComponentInParent<Canvas>() != null ? GetComponentInParent<Canvas>().transform : transform;
            _root = UiFactory.Stretch("MenuRoot", canvas);
            UiFactory.Image(_root, UiTheme.Navy, null, false);
            var bg = UiFactory.Stretch("Glow", _root);
            UiFactory.Image(bg, new Color(0.23f, 0.16f, 0.42f, 0.35f), UiSprites.Circle, false);
            bg.anchorMin = new Vector2(-0.2f, 0.25f);
            bg.anchorMax = new Vector2(0.6f, 1.6f);
            var safe = UiFactory.Stretch("Safe", _root);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            if (characterSource != null) _preview = CharacterPreview.Create(characterSource);

            var toastRt = UiFactory.Rect("Toast", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(1400, 70));
            _toast = UiFactory.Label(toastRt, "", 34, UiTheme.Amber, TextAnchor.MiddleCenter, FontStyle.Normal);

            foreach (Screen s in Enum.GetValues(typeof(Screen)))
            {
                var rt = UiFactory.Stretch(s.ToString(), safe);
                _screens[s] = rt;
                rt.gameObject.SetActive(false);
            }
            _toast.transform.parent.SetAsLastSibling();

            BuildSplash(); BuildLogin(); BuildHome(); BuildPlay(); BuildMatchmaking(); BuildCreateRoom(); BuildJoinRoom();
            BuildCharacter(); BuildInventory(); BuildLeaderboard(); BuildProfile(); BuildSettings(); BuildLoading(); BuildMaps();

            string message = SessionMode.LastDisconnectMessage;
            SessionMode.LastDisconnectMessage = null;
            if (_splashShown) Show(PlayerPrefs.GetInt(OnboardedKey, 0) == 1 ? Screen.Home : Screen.Login, push: false);
            else { _splashShown = true; Show(Screen.Splash, push: false); }
            if (!string.IsNullOrEmpty(message)) Toast(message);
            if (_progress != null) _progress.Changed += RefreshAll;
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= RefreshAll;
            if (_cloud != null) _cloud.Changed -= OnCloudChanged;
            if (_preview != null) Destroy(_preview.gameObject);
        }

        private float _splashUntil;

        private void Update()
        {
            if (Current == Screen.Splash && Time.unscaledTime >= _splashUntil)
                Show(PlayerPrefs.GetInt(OnboardedKey, 0) == 1 ? Screen.Home : Screen.Login, push: false);
            if (_toast.text.Length > 0 && Time.unscaledTime > _toastUntil) _toast.text = string.Empty;
            if (Current == Screen.Matchmaking || Current == Screen.Loading) SpinSpinners();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Back(); // Android back button maps to Escape
        }

        // ---------------- navigation ----------------

        public void Show(Screen s, bool push = true)
        {
            if (push && Current != s && Current != Screen.Splash && Current != Screen.Loading && Current != Screen.Matchmaking) _history.Push(Current);
            foreach (var kv in _screens) kv.Value.gameObject.SetActive(kv.Key == s);
            Current = s;
            if (s == Screen.Splash) _splashUntil = Time.unscaledTime + 1.6f;
            RefreshAll();
            if (_preview != null)
            {
                if (s == Screen.Home) _preview.Attach(_homePreviewSlot);
                if (s == Screen.Character) _preview.Attach(_charPreviewSlot);
                _preview.SetVisible(s == Screen.Character || s == Screen.Home);
            }
        }

        public void Back()
        {
            if (Current == Screen.Home || Current == Screen.Splash || Current == Screen.Login || _busy) return;
            Show(_history.Count > 0 ? _history.Pop() : Screen.Home, push: false);
        }

        private void Toast(string text)
        {
            _toast.text = text;
            _toastUntil = Time.unscaledTime + 3f;
        }

        // ---------------- shared widgets ----------------

        private static RectTransform At(Transform parent, string name, Vector2 pos, Vector2 size) =>
            UiFactory.Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);

        private static Text Title(Transform screen, string text, float y = 420f, int size = 72)
        {
            var rt = At(screen, "Title", new Vector2(0, y), new Vector2(1400, 110));
            return UiFactory.Label(rt, text, size, UiTheme.Amber);
        }

        private Button BackButton(Transform screen)
        {
            var rt = UiFactory.Rect("Back", screen, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40, -40), new Vector2(200, 90));
            var img = UiFactory.Image(rt, UiTheme.ButtonIdle, UiSprites.Rounded);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(Back);
            UiFactory.Label(rt, "< Back", 34, UiTheme.Text);
            return b;
        }

        private static Image Card(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var rt = At(parent, name, pos, size);
            return UiFactory.Image(rt, UiTheme.NavyPanel, UiSprites.Rounded);
        }

        private static Text Body(Transform parent, string name, string text, Vector2 pos, Vector2 size, int fontSize = 32, TextAnchor align = TextAnchor.MiddleCenter, Color? color = null)
        {
            var rt = At(parent, name, pos, size);
            var t = UiFactory.Label(rt, text, fontSize, color ?? UiTheme.Text, align, FontStyle.Normal);
            t.supportRichText = true;
            return t;
        }

        private readonly List<RectTransform> _spinners = new List<RectTransform>();

        private RectTransform Spinner(Transform parent, Vector2 pos)
        {
            var rt = At(parent, "Spinner", pos, new Vector2(120, 120));
            var ring = UiFactory.Image(rt, new Color(1f, 1f, 1f, 0.15f), UiSprites.Circle, false);
            var arc = UiFactory.Stretch("Arc", rt);
            var a = UiFactory.Image(arc, UiTheme.Amber, UiSprites.Circle, false);
            a.type = Image.Type.Filled;
            a.fillMethod = Image.FillMethod.Radial360;
            a.fillAmount = 0.25f;
            var hole = At(rt, "Hole", Vector2.zero, new Vector2(84, 84));
            UiFactory.Image(hole, UiTheme.Navy, UiSprites.Circle, false);
            _spinners.Add(arc);
            return rt;
        }

        private void SpinSpinners()
        {
            foreach (var s in _spinners) if (s != null && s.gameObject.activeInHierarchy) s.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);
        }

        // ---------------- splash / login ----------------

        private void BuildSplash()
        {
            var s = _screens[Screen.Splash];
            var logo = At(s, "Logo", new Vector2(0, 60), new Vector2(1200, 240));
            UiFactory.Label(logo, "SHIFT", 200, UiTheme.Amber).gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.5f);
            Body(s, "Tagline", "Hide. Disguise. Move. Survive.", new Vector2(0, -90), new Vector2(1200, 70), 46);
            Body(s, "Studio", "BANIANTREEE", new Vector2(0, -400), new Vector2(800, 50), 28, TextAnchor.MiddleCenter, UiTheme.TextDim);
        }

#if SHIFT_SOLO
        private static bool SoloOnly => true; // browser version: no Photon, no online play
#else
        private static bool SoloOnly => false;
#endif

        private InputField _loginName;

        private void BuildLogin()
        {
            var s = _screens[Screen.Login];
            Title(s, "Welcome to SHIFT", 300);
            Body(s, "Ask", SoloOnly ? "What should we call you?" : "What should other players call you?", new Vector2(0, 170), new Vector2(1200, 60), 38);
            _loginName = TextField(s, "Name", new Vector2(0, 50), new Vector2(700, 110), LocalProfile.MaxNameLength, "Your name");
            UiFactory.MenuButton("Guest", s, new Vector2(0, -110), new Vector2(560, 120), "Play as guest", () =>
            {
                string n = string.IsNullOrWhiteSpace(_loginName.text) ? LocalProfile.DisplayName : _loginName.text;
                _progress?.Rename(n);
                LocalProfile.DisplayName = LocalProfile.Sanitize(n);
                PlayerPrefs.SetInt(OnboardedKey, 1);
                PlayerPrefs.Save();
                Show(Screen.Home, push: false);
            }, UiTheme.Orange);
            Body(s, "Note", SoloOnly ? "Your progress is saved in this browser." : "Your progress is saved on this device. Online accounts arrive in a later update.", new Vector2(0, -260), new Vector2(1300, 60), 28, TextAnchor.MiddleCenter, UiTheme.TextDim);
        }

        private static InputField TextField(Transform parent, string name, Vector2 pos, Vector2 size, int limit, string placeholderText, InputField.ContentType type = InputField.ContentType.Standard)
        {
            var rt = At(parent, name, pos, size);
            var bg = UiFactory.Image(rt, new Color(1f, 1f, 1f, 0.1f), UiSprites.Rounded);
            var text = UiFactory.Label(rt, "", 44, UiTheme.Text);
            text.supportRichText = false;
            ((Baniantree.LangText)text).Fixed = "en"; // what the player types stays as typed
            var ph = UiFactory.Label(rt, placeholderText, 38, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleCenter, FontStyle.Normal);
            var f = rt.gameObject.AddComponent<InputField>();
            f.targetGraphic = bg;
            f.textComponent = text;
            f.placeholder = ph;
            f.characterLimit = limit;
            f.contentType = type;
            return f;
        }

        // ---------------- home ----------------

        private RectTransform _homePreviewSlot, _charPreviewSlot;
        private Text _homeName, _homeLevel, _homeCoins;
        private Image _homeXp;

        private void BuildHome()
        {
            var s = _screens[Screen.Home];
            var header = UiFactory.Rect("Header", s, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40, -30), new Vector2(760, 170));
            UiFactory.Image(header, UiTheme.NavyPanel, UiSprites.Rounded);
            _homeName = Body(header, "Name", "", new Vector2(40, 40), new Vector2(560, 60), 42, TextAnchor.MiddleLeft);
            _homeName.fontStyle = FontStyle.Bold;
            _homeLevel = Body(header, "Level", "", new Vector2(40, -10), new Vector2(560, 44), 30, TextAnchor.MiddleLeft, UiTheme.TextDim);
            var xpBg = At(header, "XpBar", new Vector2(0, -55), new Vector2(680, 22));
            UiFactory.Image(xpBg, new Color(1f, 1f, 1f, 0.12f), UiSprites.Rounded, false);
            var fill = UiFactory.Stretch("Fill", xpBg);
            _homeXp = UiFactory.Image(fill, UiTheme.Amber, UiSprites.Rounded, false);
            _homeXp.type = Image.Type.Filled;
            _homeXp.fillMethod = Image.FillMethod.Horizontal;

            var coins = UiFactory.Rect("Coins", s, Vector2.one, Vector2.one, Vector2.one, new Vector2(-40, -30), new Vector2(320, 100));
            UiFactory.Image(coins, UiTheme.NavyPanel, UiSprites.Rounded);
            _homeCoins = UiFactory.Label(coins, "", 40, UiTheme.Amber);

            _homePreviewSlot = At(s, "PreviewSlot", new Vector2(480, 20), new Vector2(480, 640));
            var logo = At(s, "Logo", new Vector2(-420, 110), new Vector2(800, 200));
            UiFactory.Label(logo, "SHIFT", 150, UiTheme.Amber);
            UiFactory.MenuButton("Play", s, new Vector2(-420, -70), new Vector2(620, 150), "PLAY", () => Show(Screen.Play), UiTheme.Orange)
                .GetComponentInChildren<Text>().fontSize = 64;

            BuildFestivalBanner(s);

            string[] labels = { "Character", "Inventory", "Leaderboard", "Profile", "Settings" };
            Screen[] targets = { Screen.Character, Screen.Inventory, Screen.Leaderboard, Screen.Profile, Screen.Settings };
            for (int i = 0; i < labels.Length; i++)
            {
                var target = targets[i];
                UiFactory.MenuButton(labels[i], s, new Vector2(-760 + i * 340, -360), new Vector2(310, 100), labels[i], () => Show(target), UiTheme.PurpleLight);
            }
        }

        private GameObject _festivalBanner;
        private Text _festivalText;
        private Button _festivalClaim;
        private Image _glow;

        /// <summary>Shown on the home screen while Pongal or Diwali is on: greeting and the free festival gift.</summary>
        private void BuildFestivalBanner(Transform home)
        {
            var rt = At(home, "Festival", new Vector2(-420, -205), new Vector2(760, 96));
            UiFactory.Image(rt, new Color(0.45f, 0.18f, 0.32f, 0.92f), UiSprites.Rounded);
            _festivalText = Body(rt, "Text", "", new Vector2(-120, 0), new Vector2(500, 86), 30, TextAnchor.MiddleLeft, UiTheme.Amber);
            _festivalClaim = UiFactory.MenuButton("Claim", rt, new Vector2(250, 0), new Vector2(220, 76), "Claim gift", ClaimGift, UiTheme.Orange);
            _festivalClaim.GetComponentInChildren<Text>().fontSize = 28;
            _festivalBanner = rt.gameObject;
        }

        private void ClaimGift()
        {
            var f = SeasonalTheme.Today;
            if (_progress != null && _progress.ClaimFestivalGift() && CosmeticCatalog.TryGetFestivalGift(f, out var c))
                Toast($"{SeasonalCalendar.Greeting(f)} {c.Name} is yours and equipped.");
            else Toast("Already claimed. See you next festival!");
            RefreshHome();
        }

        private void RefreshFestival()
        {
            var today = SeasonalTheme.Today;
            var p = _progress?.Profile;
            bool on = today != Festival.None && _festivalBanner != null;
            if (_festivalBanner != null) _festivalBanner.SetActive(on);
            if (_glow == null && _root != null)
            {
                var g = _root.Find("Glow");
                if (g != null) _glow = g.GetComponent<Image>();
            }
            if (_glow != null)
            {
                var theme = SeasonalTheme.Current;
                _glow.color = theme == Festival.Diwali ? new Color(0.85f, 0.45f, 0.12f, 0.35f)
                    : theme == Festival.Pongal ? new Color(0.35f, 0.6f, 0.2f, 0.35f)
                    : new Color(0.23f, 0.16f, 0.42f, 0.35f);
            }
            if (!on || p == null) return;
            CosmeticCatalog.TryGetFestivalGift(today, out var gift);
            bool owned = p.Owns(gift.Id);
            _festivalText.text = $"<b>{SeasonalCalendar.Greeting(today)}</b>\n<size=24>{(owned ? $"You have the {gift.Name}. Market decorated!" : $"Free festival gift: {gift.Name}")}</size>";
            _festivalClaim.gameObject.SetActive(!owned);
        }

        private void RefreshHome()
        {
            RefreshFestival();
            var p = _progress?.Profile;
            if (p == null) return;
            _homeName.text = p.DisplayName;
            _homeLevel.text = $"Level {p.Level}   ·   {p.XpIntoLevel} / {Levels.XpToNext(p.Level)} XP";
            _homeXp.fillAmount = Mathf.Clamp01(p.XpIntoLevel / (float)Levels.XpToNext(p.Level));
            _homeCoins.text = $"{p.Coins} coins";
            if (_preview != null) _preview.Apply(p.EquippedColor, p.EquippedHat, p.EquippedTrail);
        }

        // ---------------- play / matchmaking / rooms ----------------

        private void BuildPlay()
        {
            var s = _screens[Screen.Play];
            BackButton(s);
            Title(s, "Play");
            // Map for solo, free roam and rooms you host (quick-match rooms then rotate).
            _playMap = UiFactory.MenuButton("Map", s, new Vector2(520, 420), new Vector2(480, 86), "", () => Show(Screen.Maps), UiTheme.PurpleLight);
            _playMap.GetComponentInChildren<Text>().fontSize = 30;
#if SHIFT_SOLO
            // Browser version: no online play, so solo takes the middle of the screen.
            const float soloY = 170f;
            Body(s, "SoloHint", "Hide as an everyday object, or hunt the bots that do. The map moves every minute.", new Vector2(0, 150), new Vector2(1300, 90), 34, TextAnchor.MiddleCenter);
#else
            const float soloY = 0f;
            PlayCard(s, new Vector2(-480, 90), "Quick match", "Join a public match with players nearby, or open one.", "Find match", UiTheme.Orange,
                () => StartOnline(n => n.QuickMatchAsync(0), Screen.Matchmaking));
            PlayCard(s, new Vector2(0, 90), "Private room", "Pick the map and size, then share the room code.", "Create room", UiTheme.Orange,
                () => Show(Screen.CreateRoom));
            PlayCard(s, new Vector2(480, 90), "Join a room", "Got a code from a friend? Enter it here.", "Enter code", UiTheme.PurpleLight,
                () => Show(Screen.JoinRoom));
#endif
            // Offline: a full match against bots, or free roam to practise moving and disguising.
            Button bots = null, role = null;
            bots = UiFactory.MenuButton("SoloBots", s, new Vector2(-330, -190 + soloY), new Vector2(400, 70), "", () =>
            {
                _soloBots = _soloBots >= 9 ? 3 : _soloBots + 2;
                bots.GetComponentInChildren<Text>().text = BotsLabel();
            }, UiTheme.PurpleLight);
            bots.GetComponentInChildren<Text>().text = BotsLabel();
            bots.GetComponentInChildren<Text>().fontSize = 28;
            role = UiFactory.MenuButton("SoloRole", s, new Vector2(110, -190 + soloY), new Vector2(400, 70), "", () =>
            {
                _soloRole = (_soloRole + 1) % 3;
                role.GetComponentInChildren<Text>().text = RoleLabel();
            }, UiTheme.PurpleLight);
            role.GetComponentInChildren<Text>().text = RoleLabel();
            role.GetComponentInChildren<Text>().fontSize = 28;
            UiFactory.MenuButton("Solo", s, new Vector2(-330, -300 + soloY), new Vector2(620, 110), "Play solo vs bots", PlaySolo, UiTheme.Orange);
            UiFactory.MenuButton("Practice", s, new Vector2(330, -300 + soloY), new Vector2(620, 110), "Free roam (practice)", PlayOffline, UiTheme.Purple);
        }

        private int _soloBots = 5, _soloRole;
        private string BotsLabel() => $"Bots: {_soloBots}  >";
        private string RoleLabel() => "Your role: " + (_soloRole == 1 ? "Hider" : _soloRole == 2 ? "Seeker" : "Random") + "  >";

        /// <summary>Free roam: the map with no match, no bots.</summary>
        public void PlayOffline()
        {
            SessionMode.SoloBots = 0;
            SceneManager.LoadScene(MapCatalog.Selected.Scene);
        }

        /// <summary>A full offline match against AI hiders and seekers.</summary>
        public void PlaySolo()
        {
            SessionMode.SoloBots = _soloBots;
            SessionMode.SoloRole = _soloRole;
            SceneManager.LoadScene(MapCatalog.Selected.Scene);
        }

        private void PlayCard(Transform parent, Vector2 pos, string title, string text, string action, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var card = Card(parent, title, pos, new Vector2(440, 420)).transform;
            Body(card, "T", $"<b>{title}</b>", new Vector2(0, 140), new Vector2(400, 70), 44, TextAnchor.MiddleCenter, UiTheme.Amber);
            Body(card, "D", text, new Vector2(0, 30), new Vector2(380, 150), 30);
            UiFactory.MenuButton("Go", card, new Vector2(0, -140), new Vector2(360, 100), action, onClick, color);
        }

        private Text _mmStatus, _mmTime;
        private float _mmStart;

        private void BuildMatchmaking()
        {
            var s = _screens[Screen.Matchmaking];
            Title(s, "Finding a match", 250);
            Spinner(s, new Vector2(0, 40));
            _mmStatus = Body(s, "Status", "Looking for an open room…", new Vector2(0, -110), new Vector2(1200, 60), 36);
            _mmTime = Body(s, "Time", "", new Vector2(0, -170), new Vector2(600, 50), 30, TextAnchor.MiddleCenter, UiTheme.TextDim);
            UiFactory.MenuButton("Cancel", s, new Vector2(0, -320), new Vector2(400, 100), "Cancel", CancelOnline, UiTheme.Purple);
        }

        private Text _createPlayers, _createMapName;
        private Image _mapCard;
        private RawImage _createThumb;
        private Button _playMap;

        private void BuildCreateRoom()
        {
            var s = _screens[Screen.CreateRoom];
            BackButton(s);
            Title(s, "Create private room");
            // Map: the picked map with its thumbnail; "Change map" opens the picker.
            Body(s, "MapLabel", "Map", new Vector2(-380, 260), new Vector2(500, 50), 34, TextAnchor.MiddleLeft, UiTheme.TextDim);
            _mapCard = Card(s, "MapCard", new Vector2(-380, 40), new Vector2(560, 380));
            var outline = _mapCard.gameObject.AddComponent<Outline>();
            outline.effectColor = UiTheme.Amber;
            outline.effectDistance = new Vector2(4, -4);
            _createThumb = Thumb(_mapCard.transform, new Vector2(0, 60), new Vector2(520, 230));
            _createMapName = Body(_mapCard.transform, "Name", "", new Vector2(0, -95), new Vector2(520, 56), 40, TextAnchor.MiddleCenter, UiTheme.Amber);
            UiFactory.MenuButton("ChangeMap", _mapCard.transform, new Vector2(0, -155), new Vector2(300, 60), "Change map", () => Show(Screen.Maps), UiTheme.Purple)
                .GetComponentInChildren<Text>().fontSize = 28;

            Body(s, "PlayersLabel", "Players", new Vector2(380, 260), new Vector2(500, 50), 34, TextAnchor.MiddleLeft, UiTheme.TextDim);
            var stepper = Card(s, "Players", new Vector2(380, 150), new Vector2(560, 140)).transform;
            UiFactory.MenuButton("Minus", stepper, new Vector2(-200, 0), new Vector2(110, 100), "-", () => { _maxPlayers = Mathf.Max(2, _maxPlayers - 2); RefreshAll(); }, UiTheme.Purple);
            UiFactory.MenuButton("Plus", stepper, new Vector2(200, 0), new Vector2(110, 100), "+", () => { _maxPlayers = Mathf.Min(16, _maxPlayers + 2); RefreshAll(); }, UiTheme.Purple);
            _createPlayers = Body(stepper, "Count", "", Vector2.zero, new Vector2(260, 80), 48);
            Body(s, "Teams", "Teams are picked automatically when the match starts.", new Vector2(380, 30), new Vector2(560, 90), 26, TextAnchor.MiddleCenter, UiTheme.TextDim);
            UiFactory.MenuButton("Create", s, new Vector2(0, -300), new Vector2(560, 120), "Create room", () => StartOnline(n => n.HostPrivateAsync(_maxPlayers), Screen.Loading), UiTheme.Orange);
        }

        private InputField _joinCode;

        private void BuildJoinRoom()
        {
            var s = _screens[Screen.JoinRoom];
            BackButton(s);
            Title(s, "Join a room");
            Body(s, "Ask", "Enter the 6-character code from the host's screen.", new Vector2(0, 180), new Vector2(1200, 60), 36);
            _joinCode = TextField(s, "Code", new Vector2(0, 50), new Vector2(620, 130), RoomCode.Length, "ROOM CODE", InputField.ContentType.Alphanumeric);
            _joinCode.onValidateInput += (t, i, c) => char.ToUpperInvariant(c);
            UiFactory.MenuButton("Join", s, new Vector2(0, -130), new Vector2(460, 120), "Join", () =>
            {
                string code = RoomCode.Normalize(_joinCode.text);
                if (!RoomCode.IsValid(code)) { Toast("Room codes are 6 letters or numbers."); return; }
                StartOnline(n => n.JoinByCodeAsync(code), Screen.Loading);
            }, UiTheme.Orange);
        }

        private Text _loadingText, _loadingTitle;

        private void BuildLoading()
        {
            var s = _screens[Screen.Loading];
            _loadingTitle = Title(s, "Loading", 230, 80);
            Spinner(s, new Vector2(0, 30));
            _loadingText = Body(s, "Status", "Connecting…", new Vector2(0, -120), new Vector2(1200, 60), 36);
            Body(s, "Tip", "Tip: standing still keeps you off the Echo Scanner.", new Vector2(0, -330), new Vector2(1300, 50), 28, TextAnchor.MiddleCenter, UiTheme.TextDim);
        }

        private async void StartOnline(Func<INetworkService, Task<SessionResult>> start, Screen progressScreen)
        {
            if (_busy) return;
            if (!Services.TryGet<INetworkService>(out var net)) { Toast("Online play isn't available in this build."); return; }
            _busy = true;
            _cancelRequested = false;
            var from = Current;
            Show(progressScreen, push: false);
            _mmStart = Time.unscaledTime;
            if (_mmTime != null) _mmTime.text = string.Empty;
            if (_loadingText != null) _loadingText.text = "Connecting…";
            SessionResult result;
            try { result = await start(net); }
            catch (Exception e) { result = SessionResult.Failure(e.Message); }
            if (this == null) return; // the match scene is loading
            _busy = false;
            if (_cancelRequested)
            {
                if (result.Ok) await net.LeaveAsync();
                if (this != null) Show(Screen.Play, push: false);
                return;
            }
            if (!result.Ok)
            {
                Show(from == Screen.Matchmaking ? Screen.Play : from, push: false);
                Toast(result.Error);
                return;
            }
            Show(Screen.Loading, push: false);
            string mapName = net.IsAuthority ? MapCatalog.Selected.DisplayName : "the map";
            _loadingTitle.text = net.IsAuthority ? MapCatalog.Selected.DisplayName : "Joining";
            _loadingText.text = string.IsNullOrEmpty(result.RoomCode) ? $"Loading {mapName}…" : $"Room {result.RoomCode}: loading {mapName}…";
        }

        private void CancelOnline()
        {
            _cancelRequested = true;
            _mmStatus.text = "Cancelling…";
        }

        // ---------------- character / inventory ----------------

        private static readonly CosmeticSlot[] Slots = { CosmeticSlot.Color, CosmeticSlot.Hat, CosmeticSlot.Trail, CosmeticSlot.Emote };
        private static readonly string[] SlotNames = { "Colour", "Hat", "Trail", "Emote" };
        private CosmeticSlot _charSlot = CosmeticSlot.Color, _shopSlot = CosmeticSlot.Color;
        private RectTransform _charGrid, _charTabs, _shopTabs;
        private Text _charHint, _cloudStatus;
        private Button _cloudLink, _cloudSync;
        private Image _cloudDot;
        private Shift.Cloud.ICloudSync _cloud;

        private void BuildCharacter()
        {
            var s = _screens[Screen.Character];
            BackButton(s);
            Title(s, "Character");
            _charPreviewSlot = At(s, "PreviewSlot", new Vector2(-520, -30), new Vector2(480, 660));
            _charTabs = At(s, "Tabs", new Vector2(300, 300), new Vector2(1000, 80));
            _charGrid = At(s, "Items", new Vector2(300, 40), new Vector2(1000, 420));
            _charHint = Body(s, "Hint", "", new Vector2(300, -190), new Vector2(1000, 44), 26, TextAnchor.MiddleCenter, UiTheme.TextDim);
            BuildCloudCard(s, new Vector2(300, -330));
        }

        /// <summary>Where the profile is saved: status line, Sync now, Link Google.</summary>
        private void BuildCloudCard(Transform screen, Vector2 pos)
        {
            var card = Card(screen, "Cloud", pos, new Vector2(1000, 150)).transform;
            var dot = At(card, "Dot", new Vector2(-460, 28), new Vector2(26, 26));
            _cloudDot = UiFactory.Image(dot, UiTheme.TextDim, UiSprites.Circle, false);
            Body(card, "Heading", "<b>Cloud save</b>  <size=24><color=#9A93B8>Baniantree account · owned items, loadout and progress on every device</color></size>",
                new Vector2(30, 30), new Vector2(940, 44), 30, TextAnchor.MiddleLeft, UiTheme.Text).rectTransform.anchoredPosition = new Vector2(30, 30);
            _cloudStatus = Body(card, "Status", "", new Vector2(-170, -30), new Vector2(620, 50), 26, TextAnchor.MiddleLeft, UiTheme.Text);
            _cloudSync = UiFactory.MenuButton("Sync", card, new Vector2(220, -30), new Vector2(170, 70), "Sync now", () =>
            {
                if (_cloud != null) { _cloud.SyncNow(); Toast("Syncing…"); }
                else Toast("Cloud save is off in this build: progress stays on this device.");
            }, UiTheme.PurpleLight);
            _cloudSync.GetComponentInChildren<Text>().fontSize = 26;
            _cloudLink = UiFactory.MenuButton("Link", card, new Vector2(400, -30), new Vector2(170, 70), "Link Google", () =>
            {
                if (_cloud == null) { Toast("Cloud save is off in this build."); return; }
                if (!_cloud.IsGuest) { _cloud.SignOut(); Toast("Signed out. This device keeps playing as a guest."); return; }
                if (!_cloud.CanLinkGoogle) { Toast("Google sign-in is in the Android app. Your guest progress is saved meanwhile."); return; }
                _cloud.LinkGoogle();
            }, UiTheme.Orange);
            _cloudLink.GetComponentInChildren<Text>().fontSize = 26;
        }

        private void BindCloud()
        {
            if (_cloud != null) return;
            if (Services.TryGet(out _cloud)) _cloud.Changed += OnCloudChanged;
        }

        private void OnCloudChanged()
        {
            if (this == null) return;
            RefreshCloud();
        }

        private void RefreshCloud()
        {
            BindCloud();
            if (_cloudStatus == null) return;
            if (_cloud == null)
            {
                _cloudStatus.text = "Off in this build: progress is kept on this device";
                _cloudDot.color = UiTheme.TextDim;
                _cloudLink.GetComponentInChildren<Text>().text = "Link Google";
                return;
            }
            _cloudStatus.text = _cloud.StatusText;
            var st = _cloud.Status;
            _cloudDot.color = st == Shift.Cloud.CloudStatus.Synced ? new Color(0.35f, 0.85f, 0.5f)
                : st == Shift.Cloud.CloudStatus.Syncing || st == Shift.Cloud.CloudStatus.SigningIn ? UiTheme.Amber
                : st == Shift.Cloud.CloudStatus.Offline ? new Color(0.55f, 0.6f, 0.75f) : UiTheme.Danger;
            _cloudLink.GetComponentInChildren<Text>().text = _cloud.IsGuest ? "Link Google" : "Sign out";
        }

        private void Tabs(RectTransform row, CosmeticSlot current, Action<CosmeticSlot> pick)
        {
            Clear(row);
            for (int i = 0; i < Slots.Length; i++)
            {
                var slot = Slots[i];
                bool on = slot == current;
                var b = UiFactory.MenuButton("Tab" + i, row, Vector2.zero, new Vector2(236, 70), SlotNames[i], () => pick(slot),
                    on ? UiTheme.Orange : new Color(0.25f, 0.22f, 0.35f));
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(i * 252, 0);
                b.GetComponentInChildren<Text>().fontSize = 28;
            }
        }

        /// <summary>A small picture of a cosmetic made from shapes (no image files): colour dot, hat chip, trail streak, emote bubble.</summary>
        private static void Swatch(RectTransform parent, Cosmetic c, Vector2 pos, Vector2 size, bool owned)
        {
            var sw = UiFactory.Rect("Swatch", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size);
            Color col = c.Color.a == 0f ? new Color(1f, 1f, 1f, 0.1f) : new Color(c.Color.r, c.Color.g, c.Color.b, 1f);
            if (!owned) col = new Color(col.r * 0.5f, col.g * 0.5f, col.b * 0.5f, col.a);
            switch (c.Slot)
            {
                case CosmeticSlot.Color:
                    UiFactory.Image(sw, col, UiSprites.Circle, false);
                    break;
                case CosmeticSlot.Trail:
                    for (int i = 0; i < 4; i++)
                    {
                        float k = i / 3f;
                        var bar = UiFactory.Rect("Streak" + i, sw, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(i * size.x * 0.22f, 0), new Vector2(size.x * 0.24f, size.y * (0.7f - 0.15f * i)));
                        var tint = Color.Lerp(col, new Color(c.Accent.r, c.Accent.g, c.Accent.b, 1f), k);
                        tint.a = c.Color.a == 0f ? 0.1f : 1f - 0.22f * i;
                        UiFactory.Image(bar, tint, UiSprites.Rounded, false);
                    }
                    break;
                case CosmeticSlot.Emote:
                    UiFactory.Image(sw, col, UiSprites.Rounded, false);
                    UiFactory.Label(sw, string.IsNullOrEmpty(c.Line) ? "Hey!" : c.Line, 18, new Color(0.08f, 0.05f, 0.15f));
                    break;
                default:
                    UiFactory.Image(sw, col, UiSprites.Rounded, false);
                    if (c.Accent.a > 0f)
                    {
                        var band = UiFactory.Rect("Band", sw, new Vector2(0f, 0f), new Vector2(1f, 0.28f), new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
                        UiFactory.Image(band, owned ? c.Accent : c.Accent * 0.5f, UiSprites.Rounded, false);
                    }
                    break;
            }
        }

        private static string LockText(PlayerProfile p, Cosmetic c)
        {
            if (c.IsPlayUnlock) return $"{Mathf.Min(p.StatValue(c.Stat), c.Target)} / {c.Target}";
            if (c.IsFestivalGift) return SeasonalCalendar.Name(c.Festival) + " gift";
            if (p.Level < c.MinLevel) return $"Level {c.MinLevel}";
            return $"{c.Price} coins";
        }

        /// <summary>Opens a cosmetics tab on the Character and Inventory screens.</summary>
        public void ShowCosmeticSlot(CosmeticSlot slot)
        {
            _charSlot = _shopSlot = slot;
            RefreshAll();
        }

        private void RefreshCharacter()
        {
            var p = _progress?.Profile;
            RefreshCloud();
            if (p == null || _charGrid == null) return;
            Tabs(_charTabs, _charSlot, slot => { _charSlot = slot; RefreshCharacter(); });
            Clear(_charGrid);
            int i = 0;
            foreach (var c in CosmeticCatalog.InSlot(_charSlot))
            {
                byte id = c.Id;
                bool owned = p.Owns(id);
                if (c.IsFestivalGift && !owned) continue;
                bool equipped = p.IsEquipped(id);
                var card = UiFactory.Rect("Item" + id, _charGrid, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2((i % 5) * 200, -(i / 5) * 210), new Vector2(188, 198));
                var bg = UiFactory.Image(card, equipped ? new Color(0.3f, 0.24f, 0.5f) : UiTheme.NavyPanel, UiSprites.Rounded);
                Swatch(card, c, new Vector2(0, -14), _charSlot == CosmeticSlot.Emote ? new Vector2(160, 70) : new Vector2(90, 90), owned);
                var name = UiFactory.Rect("Name", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(184, 40));
                UiFactory.Label(name, c.Name, 24, owned ? UiTheme.Text : UiTheme.TextDim);
                var state = UiFactory.Rect("State", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 12), new Vector2(184, 36));
                UiFactory.Label(state, equipped ? "Equipped" : owned ? "Tap to wear" : LockText(p, c), 22, equipped ? UiTheme.Amber : owned ? UiTheme.TextDim : new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleCenter, FontStyle.Normal);
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                var cos = c;
                b.onClick.AddListener(() =>
                {
                    if (_progress.Equip(id)) Toast($"{cos.Name} equipped");
                    else if (cos.IsPlayUnlock) Toast($"{CosmeticCatalog.StatLabel(cos.Stat, cos.Target)} to unlock it ({p.StatValue(cos.Stat)} so far).");
                    else Toast("Buy it in the Inventory first.");
                });
                i++;
            }
            _charHint.text = _charSlot == CosmeticSlot.Trail ? "Trails show while you run as a person, never while disguised."
                : _charSlot == CosmeticSlot.Emote ? "Your emote is the line over your head when you taunt or land a shove."
                : "New items unlock by playing: catch, survive, escape, build shelters, land shoves.";
        }

        private RectTransform _shopGrid;
        private Text _shopCoins;

        private void BuildInventory()
        {
            var s = _screens[Screen.Inventory];
            BackButton(s);
            Title(s, "Inventory");
            _shopCoins = Body(s, "Coins", "", new Vector2(0, 330), new Vector2(800, 60), 40, TextAnchor.MiddleCenter, UiTheme.Amber);
            _shopTabs = At(s, "Tabs", new Vector2(0, 245), new Vector2(1000, 80));
            _shopGrid = At(s, "Grid", new Vector2(0, -110), new Vector2(1544, 620));
        }

        private void RefreshInventory()
        {
            var p = _progress?.Profile;
            if (p == null || _shopGrid == null) return;
            int owned = 0;
            foreach (var x in CosmeticCatalog.All) if (p.Owns(x.Id)) owned++;
            _shopCoins.text = $"{p.Coins} coins   ·   level {p.Level}   ·   {owned} / {CosmeticCatalog.All.Length} owned";
            Tabs(_shopTabs, _shopSlot, slot => { _shopSlot = slot; RefreshInventory(); });
            Clear(_shopGrid);
            int i = 0;
            foreach (var c in CosmeticCatalog.InSlot(_shopSlot))
            {
                byte id = c.Id;
                bool own = p.Owns(id), equipped = p.IsEquipped(id), locked = p.Level < c.MinLevel;
                bool gift = c.IsFestivalGift && !own;
                bool earn = c.IsPlayUnlock && !own;
                var card = UiFactory.Rect("Item" + id, _shopGrid, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2((i % 7) * 222, -(i / 7) * 310), new Vector2(210, 296));
                UiFactory.Image(card, UiTheme.NavyPanel, UiSprites.Rounded);
                Swatch(card, c, new Vector2(0, -20), c.Slot == CosmeticSlot.Emote ? new Vector2(180, 80) : new Vector2(120, 120), own);
                var name = UiFactory.Rect("Name", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -150), new Vector2(230, 44));
                UiFactory.Label(name, c.Name, 26, UiTheme.Text);
                if (earn)
                {
                    var how = UiFactory.Rect("How", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -190), new Vector2(200, 34));
                    UiFactory.Label(how, CosmeticCatalog.StatLabel(c.Stat, c.Target), 20, UiTheme.TextDim, TextAnchor.MiddleCenter, FontStyle.Normal);
                    var bar = UiFactory.Rect("Progress", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 66), new Vector2(170, 14));
                    UiFactory.Image(bar, new Color(1f, 1f, 1f, 0.12f), UiSprites.Rounded, false);
                    var fill = UiFactory.Stretch("Fill", bar);
                    var fi = UiFactory.Image(fill, UiTheme.Amber, UiSprites.Rounded, false);
                    fi.type = Image.Type.Filled;
                    fi.fillMethod = Image.FillMethod.Horizontal;
                    fi.fillAmount = Mathf.Clamp01(p.StatValue(c.Stat) / (float)c.Target);
                }
                string label = equipped ? "Equipped" : own ? "Equip" : earn ? LockText(p, c) : gift ? SeasonalCalendar.Name(c.Festival) + " gift" : locked ? $"Level {c.MinLevel}" : $"{c.Price} coins";
                var cos = c;
                var b = UiFactory.MenuButton("Act", card, Vector2.zero, new Vector2(190, 60), label, () =>
                {
                    if (own) { _progress.Equip(id); return; }
                    if (earn) { Toast($"Earned by play: {CosmeticCatalog.StatLabel(cos.Stat, cos.Target).ToLowerInvariant()}."); return; }
                    if (gift)
                    {
                        if (SeasonalTheme.Today == cos.Festival && _progress.ClaimFestivalGift()) Toast($"{cos.Name} is yours!");
                        else Toast($"A free gift during {SeasonalCalendar.Name(cos.Festival)}. Come back then!");
                        return;
                    }
                    var r = _progress.Buy(id);
                    Toast(r == PlayerProfile.BuyResult.Ok ? $"Bought {cos.Name}!" : r == PlayerProfile.BuyResult.NotEnoughCoins ? "Not enough coins yet. Play a match!"
                        : r == PlayerProfile.BuyResult.LevelTooLow ? $"Reach level {cos.MinLevel} to unlock it." : "Can't buy that.");
                }, equipped ? new Color(0.25f, 0.5f, 0.4f) : own ? UiTheme.PurpleLight : earn ? new Color(0.3f, 0.28f, 0.4f) : gift ? new Color(0.55f, 0.25f, 0.4f) : locked ? new Color(0.3f, 0.28f, 0.4f) : UiTheme.Orange);
                var brt = (RectTransform)b.transform;
                brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0f);
                brt.anchoredPosition = new Vector2(0, 30);
                b.interactable = !equipped;
                b.GetComponentInChildren<Text>().fontSize = 24;
                i++;
            }
        }

        // ---------------- leaderboard / profile ----------------

        private Text _boardText;

        private void BuildLeaderboard()
        {
            var s = _screens[Screen.Leaderboard];
            BackButton(s);
            Title(s, "Leaderboard");
            Body(s, "Scope", "Players you've played with on this device, ranked by wins. A global board arrives with online accounts.",
                new Vector2(0, 320), new Vector2(1500, 60), 28, TextAnchor.MiddleCenter, UiTheme.TextDim);
            var card = Card(s, "Board", new Vector2(0, -60), new Vector2(1300, 640)).transform;
            _boardText = Body(card, "Rows", "", Vector2.zero, new Vector2(1220, 600), 32, TextAnchor.UpperLeft);
        }

        private void RefreshLeaderboard()
        {
            if (_boardText == null) return;
            var board = LocalLeaderboard.Load();
            var sb = new System.Text.StringBuilder();
            sb.Append("<color=#9A93B8>#     Player                          Wins    Matches    Catches    Escapes</color>\n");
            if (board.Entries.Count == 0) sb.Append("\nNo matches yet. Play one and it'll show up here.");
            for (int i = 0; i < board.Entries.Count && i < 12; i++)
            {
                var e = board.Entries[i];
                bool me = _progress != null && e.Name == _progress.Profile.DisplayName;
                sb.Append(me ? "<color=#FFB547>" : "").Append($"{i + 1,-5} {e.Name,-30} {e.Wins,6} {e.Matches,10} {e.Captures,10} {e.Escapes,10}").Append(me ? "</color>" : "").Append('\n');
            }
            _boardText.text = sb.ToString();
        }

        private Text _profileText;

        private void BuildProfile()
        {
            var s = _screens[Screen.Profile];
            BackButton(s);
            Title(s, "Profile");
            var card = Card(s, "Stats", new Vector2(0, -40), new Vector2(1100, 640)).transform;
            _profileText = Body(card, "Rows", "", Vector2.zero, new Vector2(1000, 600), 36, TextAnchor.UpperLeft);
        }

        private void RefreshProfile()
        {
            var p = _progress?.Profile;
            if (p == null || _profileText == null) return;
            _profileText.text =
                $"<size=48><b>{p.DisplayName}</b></size>\n<color=#9A93B8>Player ID {p.PlayerId?.Substring(0, Math.Min(8, p.PlayerId?.Length ?? 0))}</color>\n\n" +
                $"Level <b>{p.Level}</b>   ({p.XpIntoLevel} / {Levels.XpToNext(p.Level)} XP, {p.TotalXp} total)\n" +
                $"Coins <b>{p.Coins}</b>\n\n" +
                $"Matches played <b>{p.MatchesPlayed}</b>    won <b>{p.MatchesWon}</b>    ({p.WinRate:P0})\n" +
                $"Hiders caught <b>{p.HidersCaptured}</b>\n" +
                $"Survived as hider <b>{p.Survivals}</b>    escaped <b>{p.Escapes}</b>\n" +
                $"Objectives completed <b>{p.ObjectivesCompleted}</b>    shelters built <b>{p.SheltersBuilt}</b>    shoves landed <b>{p.ShovesLanded}</b>\n" +
                $"Cosmetics owned <b>{p.Owned.Count}</b> / {CosmeticCatalog.All.Length}";
        }

        // ---------------- settings ----------------

        private Text _sensLabel, _volLabel, _tierLabel;
        private InputField _settingsName;

        private void BuildSettings()
        {
            var s = _screens[Screen.Settings];
            BackButton(s);
            Title(s, "Settings");
            var left = Card(s, "Controls", new Vector2(-400, -50), new Vector2(740, 700)).transform;
            Body(left, "H", "<b>Controls & sound</b>", new Vector2(0, 300), new Vector2(680, 60), 38, TextAnchor.MiddleCenter, UiTheme.Amber);
            _sensLabel = Body(left, "SensL", "", new Vector2(0, 210), new Vector2(680, 50), 32);
            UiFactory.Slider("Sens", left, new Vector2(0, 160), new Vector2(560, 34), ControlSettings.MinSensitivity, ControlSettings.MaxSensitivity, ControlSettings.LookSensitivity,
                v => { ControlSettings.LookSensitivity = v; RefreshSettings(); });
            _volLabel = Body(left, "VolL", "", new Vector2(0, 90), new Vector2(680, 50), 32);
            UiFactory.Slider("Vol", left, new Vector2(0, 40), new Vector2(560, 34), 0f, 1f, AudioPrefs.MasterVolume, v => { AudioPrefs.MasterVolume = v; RefreshSettings(); });
            Toggle(left, "Invert", new Vector2(0, -60), () => "Invert look: " + (ControlSettings.InvertY ? "On" : "Off"), () => ControlSettings.InvertY = !ControlSettings.InvertY);
            Toggle(left, "Vibrate", new Vector2(0, -170), () => "Vibration: " + (ControlSettings.Vibration ? "On" : "Off"), () => ControlSettings.Vibration = !ControlSettings.Vibration);
            UiFactory.MenuButton("ResetLayout", left, new Vector2(0, -280), new Vector2(560, 90), "Reset button layout", () =>
            {
                ControlLayout.Reset();
                Toast("Button layout reset. Rearrange buttons from the in-game menu.");
            }, UiTheme.Purple);

            var right = Card(s, "Other", new Vector2(400, -50), new Vector2(740, 700)).transform;
            Body(right, "H", "<b>Graphics & account</b>", new Vector2(0, 300), new Vector2(680, 60), 38, TextAnchor.MiddleCenter, UiTheme.Amber);
            _tierLabel = Body(right, "TierL", "", new Vector2(0, 210), new Vector2(680, 50), 32);
            string[] tiers = { "Low", "Medium", "High" };
            for (int i = 0; i < 3; i++)
            {
                var tier = (GraphicsTier)i;
                UiFactory.MenuButton("Tier" + i, right, new Vector2(-220 + i * 220, 130), new Vector2(200, 90), tiers[i], () => { GraphicsPrefs.Tier = tier; RefreshSettings(); }, UiTheme.PurpleLight);
            }
            Body(right, "NameL", "Display name", new Vector2(0, 30), new Vector2(680, 50), 32);
            _settingsName = TextField(right, "Name", new Vector2(-90, -50), new Vector2(460, 96), LocalProfile.MaxNameLength, "Your name");
            UiFactory.MenuButton("SaveName", right, new Vector2(240, -50), new Vector2(180, 96), "Save", () =>
            {
                _progress?.Rename(_settingsName.text);
                LocalProfile.DisplayName = LocalProfile.Sanitize(_settingsName.text);
                Toast("Name saved");
            }, UiTheme.Orange);
            Toggle(right, "Festival", new Vector2(0, -170), () => "Festival decorations: " + (SeasonalTheme.Enabled ? "On" : "Off"),
                () => SeasonalTheme.Enabled = !SeasonalTheme.Enabled);
            Button lang = null;
            void ShowLang() => Baniantree.LangPicker.ShowName(lang.GetComponentInChildren<Text>());
            lang = UiFactory.MenuButton("Language", right, new Vector2(0, -270), new Vector2(560, 90), "", () => Baniantree.LangPicker.Open(right, UiTheme.Amber, null, ShowLang), UiTheme.Purple);
            ShowLang();
            Body(right, "Version", $"SHIFT v{Application.version}   ·   {Application.platform}", new Vector2(0, -332), new Vector2(680, 40), 24, TextAnchor.MiddleCenter, UiTheme.TextDim);
        }

        private void Toggle(Transform parent, string name, Vector2 pos, Func<string> label, Action flip)
        {
            Button b = null;
            b = UiFactory.MenuButton(name, parent, pos, new Vector2(560, 90), label(), () => { flip(); b.GetComponentInChildren<Text>().text = label(); }, UiTheme.Purple);
        }

        private void RefreshSettings()
        {
            if (_sensLabel == null) return;
            _sensLabel.text = $"Look sensitivity  {ControlSettings.LookSensitivity:0.0}×";
            _volLabel.text = $"Volume  {Mathf.RoundToInt(AudioPrefs.MasterVolume * 100)}%";
            var t = GraphicsPrefs.Settings(GraphicsPrefs.Tier);
            _tierLabel.text = $"Quality: <b>{GraphicsPrefs.Tier}</b>  ({t.TargetFps} fps, {Mathf.RoundToInt(t.RenderScale * 100)}% resolution{(t.ShadowDistance <= 0 ? ", no shadows" : "")})";
            if (_settingsName != null && !_settingsName.isFocused && _progress != null) _settingsName.text = _progress.Profile.DisplayName;
        }

        // ---------------- refresh ----------------

        // ---------------- map picker ----------------

        private readonly List<(MapInfo map, Outline outline, Text state)> _mapCards = new List<(MapInfo, Outline, Text)>();

        /// <summary>Every map as a thumbnail card (3 + 2 grid, fits 4:3 tablets to 20:9 phones). Tap to pick.</summary>
        private void BuildMaps()
        {
            var s = _screens[Screen.Maps];
            BackButton(s);
            Title(s, "Choose a map");
            Body(s, "Hint", SoloOnly ? "Used for solo matches and free roam." : "Used for solo play, free roam and rooms you host. Online rooms can vote for the next map in the lobby.",
                new Vector2(0, 330), new Vector2(1300, 50), 26, TextAnchor.MiddleCenter, UiTheme.TextDim);
            var all = MapCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                var map = all[i];
                int row = i < 3 ? 0 : 1, col = row == 0 ? i : i - 3, perRow = row == 0 ? 3 : all.Count - 3;
                var pos = new Vector2((col - (perRow - 1) * 0.5f) * 460f, row == 0 ? 130f : -215f);
                var card = Card(s, "Map_" + map.Scene, pos, new Vector2(430, 320));
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = card;
                b.onClick.AddListener(() => PickMap(map));
                var outline = card.gameObject.AddComponent<Outline>();
                outline.effectColor = UiTheme.Amber;
                outline.effectDistance = new Vector2(5, -5);
                Thumb(card.transform, new Vector2(0, 35), new Vector2(400, 225), map);
                Body(card.transform, "Name", $"<b>{map.DisplayName}</b>", new Vector2(0, -112), new Vector2(400, 50), 32, TextAnchor.MiddleLeft, UiTheme.Amber);
                var state = Body(card.transform, "State", "", new Vector2(0, -112), new Vector2(400, 50), 26, TextAnchor.MiddleRight, new Color(0.5f, 0.9f, 0.7f));
                _mapCards.Add((map, outline, state));
            }
        }

        private RawImage Thumb(Transform parent, Vector2 pos, Vector2 size, MapInfo map = null)
        {
            var rt = At(parent, "Thumb", pos, size);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            SetThumb(img, map ?? MapCatalog.Selected);
            return img;
        }

        private static void SetThumb(RawImage img, MapInfo map)
        {
            var tex = Resources.Load<Texture2D>(map.ThumbnailResource);
            img.texture = tex;
            img.color = tex != null ? Color.white : map.Accent; // flat colour if a thumbnail wasn't rendered
        }

        public void PickMap(MapInfo map)
        {
            MapCatalog.Selected = map;
            PlayerPrefs.Save();
            RefreshMapViews();
            Back();
        }

        private void RefreshMapViews()
        {
            var sel = MapCatalog.Selected;
            foreach (var (map, outline, state) in _mapCards)
            {
                bool on = map.Id == sel.Id;
                outline.enabled = on;
                state.text = on ? "Selected" : string.Empty;
            }
            if (_createThumb != null) SetThumb(_createThumb, sel);
            if (_createMapName != null) _createMapName.text = $"<b>{sel.DisplayName}</b>";
            if (_playMap != null) _playMap.GetComponentInChildren<Text>().text = $"Map: {sel.DisplayName}  >";
        }

        private void RefreshAll()
        {
            switch (Current)
            {
                case Screen.Home: RefreshHome(); break;
                case Screen.Character: RefreshCharacter(); RefreshHome(); break;
                case Screen.Inventory: RefreshInventory(); break;
                case Screen.Leaderboard: RefreshLeaderboard(); break;
                case Screen.Profile: RefreshProfile(); break;
                case Screen.Settings: RefreshSettings(); break;
                case Screen.CreateRoom:
                    if (_createPlayers != null) _createPlayers.text = $"{_maxPlayers} max";
                    RefreshMapViews();
                    break;
                case Screen.Play:
                case Screen.Maps:
                    RefreshMapViews();
                    break;
                case Screen.Matchmaking:
                    if (_mmStatus != null) _mmStatus.text = "Looking for an open room…";
                    break;
            }
        }

        private void LateUpdate()
        {
            if (Current == Screen.Matchmaking && _mmTime != null) _mmTime.text = $"{Mathf.FloorToInt(Time.unscaledTime - _mmStart)} s";
        }

        private static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
        }
    }
}
