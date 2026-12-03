using Eutopos.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.App
{
    /// <summary>Hubungkan dukungan depth dan saklar debug ke komponen kamera AR.</summary>
    public sealed class OcclusionController : MonoBehaviour
    {
        readonly OcclusionPolicy policy = new OcclusionPolicy();
        AROcclusionManager manager;
        SessionLog log;

        public string StatusText => policy.Text;

        public bool UserEnabled
        {
            get => policy.UserEnabled;
            set
            {
                if (policy.UserEnabled == value) return;
                policy.UserEnabled = value;
                ApplyAndLog();
            }
        }

        public void Init(AROcclusionManager manager, SessionLog log)
        {
            this.manager = manager;
            this.log = log;
            if (manager == null)
            {
                if (policy.Update(DepthSupport.Unsupported)) ApplyAndLog();
                return;
            }

            manager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Medium;
            manager.environmentDepthTemporalSmoothingRequested = true;
            manager.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            manager.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;
            manager.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
        }

        void Update()
        {
            if (policy.State != OcclusionState.Checking || manager == null) return;
            var descriptor = manager.descriptor;
            var support = OcclusionPolicy.FromDescriptor(descriptor != null,
                (int)(descriptor?.environmentDepthImageSupported ?? Supported.Unknown));
            if (policy.Update(support)) ApplyAndLog();
        }

        // Tampilan kedalaman ARCore untuk panel debug: biru = tanpa data, putih = dekat, hitam = 8 m atau lebih.
        RawImage depthView;

        public void ToggleDepthView()
        {
            if (depthView == null)
            {
                var canvasGo = new GameObject("DepthDebug", typeof(Canvas));
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 50;
                var go = new GameObject("Depth", typeof(RawImage));
                var rt = (RectTransform)go.transform;
                rt.SetParent(canvasGo.transform, false);
                rt.anchorMin = new Vector2(0.02f, 0.12f);
                rt.anchorMax = new Vector2(0.5f, 0.45f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                depthView = go.GetComponent<RawImage>();
                depthView.raycastTarget = false;
                var shader = Shader.Find("Eutopos/DepthDebug");
                if (shader != null) depthView.material = new Material(shader);
                depthView.gameObject.SetActive(false);
            }
            depthView.gameObject.SetActive(!depthView.gameObject.activeSelf);
        }

        void LateUpdate()
        {
            if (manager == null || depthView == null || !depthView.gameObject.activeSelf) return;
            if (manager.descriptor != null && manager.subsystem != null
                && manager.TryGetEnvironmentDepthTexture(out var tex) && tex != null)
                depthView.texture = tex;
        }


        void ApplyAndLog()
        {
            // AR Foundation mengakses subsystem saat menonaktifkan manager yang punya listener.
            if (manager != null && manager.subsystem != null) manager.enabled = policy.ManagerEnabled;
            log?.Write("occlusion", new JObject { ["state"] = StatusText, ["user"] = UserEnabled });
        }
    }
}
