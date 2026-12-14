using System.Threading.Tasks;
using Shift.Core;
using Shift.Networking;
using Shift.SaveSystem;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>
    /// Title screen (Phase 3): host a private room, join one by code, quick match, or play the
    /// offline prototype. The full menu set (profile, settings, map select…) arrives in Phase 6.
    /// </summary>
    public sealed class BootstrapMenu : MonoBehaviour
    {
        [SerializeField] private string gameScene = "NightBazaar";

        private Text _status;
        private InputField _codeField;
        private Button[] _buttons;
        private bool _busy;

        // Built at runtime (like the HUD) so button listeners are real code, not serialized events.
        private void Awake() => Build(transform);

        private void Build(Transform canvas)
        {
            var title = UiFactory.Rect("Title", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 330), new Vector2(1200, 180));
            UiFactory.Label(title, "SHIFT", 150, UiTheme.Amber);
            var tag = UiFactory.Rect("Tagline", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 220), new Vector2(1200, 70));
            UiFactory.Label(tag, "Hide. Disguise. Move. Survive.", 42, UiTheme.Text, TextAnchor.MiddleCenter, FontStyle.Normal);
            var name = UiFactory.Rect("Name", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(1200, 50));
            UiFactory.Label(name, "Playing as " + LocalProfile.DisplayName, 30, UiTheme.TextDim, TextAnchor.MiddleCenter, FontStyle.Normal);

            var host = UiFactory.MenuButton("HostPrivate", canvas, new Vector2(-300, 40), new Vector2(560, 120), "Create private room", () => Run(n => n.HostPrivateAsync(0)), UiTheme.Orange);
            var quick = UiFactory.MenuButton("QuickMatch", canvas, new Vector2(300, 40), new Vector2(560, 120), "Quick match", () => Run(n => n.QuickMatchAsync(0)), UiTheme.Orange);

            _codeField = CodeField(canvas, new Vector2(-150, -110), new Vector2(560, 110));
            var join = UiFactory.MenuButton("Join", canvas, new Vector2(300, -110), new Vector2(260, 110), "Join", JoinWithCode, UiTheme.PurpleLight);

            var offline = UiFactory.MenuButton("Play", canvas, new Vector2(0, -260), new Vector2(560, 110), "Play offline prototype", Play, UiTheme.Purple);

            var statusRt = UiFactory.Rect("Status", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -380), new Vector2(1400, 70));
            _status = UiFactory.Label(statusRt, SessionMode.LastDisconnectMessage ?? string.Empty, 34, UiTheme.Amber, TextAnchor.MiddleCenter, FontStyle.Normal);
            SessionMode.LastDisconnectMessage = null;

            _buttons = new[] { host, quick, join, offline };
            if (!Services.TryGet<INetworkService>(out _))
            {
                host.interactable = quick.interactable = join.interactable = false;
                _status.text = "Online play unavailable in this build.";
            }
        }

        private static InputField CodeField(Transform parent, Vector2 pos, Vector2 size)
        {
            var rt = UiFactory.Rect("RoomCode", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var bg = UiFactory.Image(rt, new Color(1f, 1f, 1f, 0.1f), UiSprites.Rounded);
            var text = UiFactory.Label(rt, "", 46, UiTheme.Text);
            text.supportRichText = false;
            var placeholder = UiFactory.Label(rt, "ROOM CODE", 40, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleCenter, FontStyle.Normal);
            var field = rt.gameObject.AddComponent<InputField>();
            field.targetGraphic = bg;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = RoomCode.Length;
            field.contentType = InputField.ContentType.Alphanumeric;
            field.onValidateInput += (s, i, c) => char.ToUpperInvariant(c);
            return field;
        }

        private void JoinWithCode()
        {
            string code = RoomCode.Normalize(_codeField.text);
            if (!RoomCode.IsValid(code)) { _status.text = "Enter the 6-character room code."; return; }
            Run(n => n.JoinByCodeAsync(code));
        }

        private async void Run(System.Func<INetworkService, Task<SessionResult>> start)
        {
            if (_busy || !Services.TryGet<INetworkService>(out var net)) return;
            _busy = true;
            SetInteractable(false);
            _status.text = "Connecting…";
            SessionResult result;
            try { result = await start(net); }
            catch (System.Exception e) { result = SessionResult.Failure(e.Message); }
            if (this == null) return; // scene changed: the game scene is loading
            if (!result.Ok)
            {
                _status.text = result.Error;
                SetInteractable(true);
            }
            else _status.text = "Loading the Night Bazaar…";
            _busy = false;
        }

        private void SetInteractable(bool on)
        {
            foreach (var b in _buttons) if (b != null) b.interactable = on;
        }

        public void Play() => SceneManager.LoadScene(gameScene);
    }
}
