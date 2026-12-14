using UnityEngine;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>Phase 1 test-scene overlay: build info and a smoothed frame rate, so a device run shows it is alive.</summary>
    public sealed class BootstrapStatus : MonoBehaviour
    {
        [SerializeField] private Text label;
        [SerializeField] private string networkNote = "Network: Photon Fusion not imported yet";

        private float _smoothedDt = 1f / 60f;
        private float _nextRefresh;

        public float SmoothedFps => 1f / Mathf.Max(0.0001f, _smoothedDt);

        private void Awake()
        {
            // Developer overlay: hidden in release builds.
            if (label != null && !Debug.isDebugBuild) label.gameObject.SetActive(false);
        }

        private void Update()
        {
            _smoothedDt = Mathf.Lerp(_smoothedDt, Time.unscaledDeltaTime, 0.05f);
            if (label == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            label.text =
                $"SHIFT  v{Application.version}\n" +
                $"{Application.platform} · {SystemInfo.deviceModel}\n" +
                $"{SmoothedFps:0} fps · target {Application.targetFrameRate}\n" +
                networkNote;
        }

        public void Bind(Text text) => label = text;
    }
}
