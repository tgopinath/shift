using Shift.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace Shift.UI
{
    /// <summary>
    /// A turning 3D preview of the player's character for the menus, rendered by its own camera into
    /// a RawImage. Built from the player prefab's HumanVisual so it always matches the game.
    /// </summary>
    public sealed class CharacterPreview : MonoBehaviour
    {
        private static readonly Vector3 StagePosition = new Vector3(0f, -200f, 0f);

        private Camera _cam;
        private RenderTexture _rt;
        private RawImage _image;
        private Transform _model;
        private CosmeticApplier _cosmetics;

        public static CharacterPreview Create(GameObject playerPrefab)
        {
            var src = playerPrefab.transform.Find("HumanVisual");
            if (src == null) return null;
            var stage = new GameObject("CharacterPreviewStage");
            stage.transform.position = StagePosition;
            var p = stage.AddComponent<CharacterPreview>();

            var model = Instantiate(src.gameObject, stage.transform);
            model.name = "PreviewCharacter";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
            p._model = model.transform;
            p._cosmetics = stage.AddComponent<CosmeticApplier>();

            var light = new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.85f, 0.7f);
            light.range = 6f;
            light.intensity = 3f;
            light.transform.localPosition = new Vector3(1f, 2f, 2f);

            p._rt = new RenderTexture(768, 1024, 16) { name = "CharacterPreviewRT" };
            var camGo = new GameObject("PreviewCamera");
            camGo.transform.SetParent(stage.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.0f, 3.4f);
            camGo.transform.localRotation = Quaternion.Euler(6f, 180f, 0f);
            p._cam = camGo.AddComponent<Camera>();
            p._cam.clearFlags = CameraClearFlags.SolidColor;
            p._cam.backgroundColor = new Color(0, 0, 0, 0);
            p._cam.fieldOfView = 34f;
            p._cam.nearClipPlane = 0.1f;
            p._cam.farClipPlane = 10f;
            p._cam.targetTexture = p._rt;
            p._cam.cullingMask = 1; // Default layer only
            return p;
        }

        /// <summary>Shows the preview inside a UI rect (creates the RawImage on first use).</summary>
        public void Attach(RectTransform parent)
        {
            if (_image == null)
            {
                var rt = UiFactory.Stretch("Preview", parent);
                _image = rt.gameObject.AddComponent<RawImage>();
                _image.texture = _rt;
                _image.raycastTarget = false;
            }
            else _image.transform.SetParent(parent, false);
        }

        public void SetVisible(bool on)
        {
            if (_cam != null) _cam.enabled = on;
            if (_image != null) _image.enabled = on;
        }

        public void Apply(byte color, byte hat) => _cosmetics?.Apply(color, hat);
        public void Apply(byte color, byte hat, byte trail) => _cosmetics?.Apply(color, hat, trail);

        private void Update()
        {
            if (_model != null && _cam != null && _cam.enabled) _model.Rotate(0f, 25f * Time.unscaledDeltaTime, 0f);
        }

        private void OnDestroy()
        {
            if (_rt != null) _rt.Release();
        }
    }
}
