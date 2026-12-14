using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>Phase 2 title screen: a single working button into the Night Bazaar prototype.</summary>
    public sealed class BootstrapMenu : MonoBehaviour
    {
        [SerializeField] private string gameScene = "NightBazaar";

        // Built at runtime (like the HUD) so button listeners are real code, not serialized events.
        private void Awake() => Build(transform);

        private void Build(Transform canvas)
        {
            var title = UiFactory.Rect("Title", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 200), new Vector2(1200, 200));
            UiFactory.Label(title, "SHIFT", 160, UiTheme.Amber);
            var tag = UiFactory.Rect("Tagline", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1200, 80));
            UiFactory.Label(tag, "Hide. Disguise. Move. Survive.", 44, UiTheme.Text, TextAnchor.MiddleCenter, FontStyle.Normal);
            UiFactory.MenuButton("Play", canvas, new Vector2(0, -90), new Vector2(560, 130), "Play prototype", Play, UiTheme.Orange);
        }

        public void Play() => SceneManager.LoadScene(gameScene);
    }
}
