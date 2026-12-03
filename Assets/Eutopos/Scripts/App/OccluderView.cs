using Eutopos.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eutopos.App
{
    /// <summary>
    /// Menampilkan mesh penghalang peta sebagai anak BuildingRoot dalam mode depth-only (atau oranye transparan saat
    /// tampilan debug aktif).
    /// </summary>
    public sealed class OccluderView : MonoBehaviour
    {
        const string DepthShaderName = "Eutopos/OccluderDepth";
        const string DebugShaderName = "Eutopos/RouteArrow";
        static readonly Color DebugColor = new Color(1f, 0.45f, 0.1f, 0.35f);

        static bool warnedMissingDepthShader;

        MeshFilter meshFilter;
        MeshRenderer meshRenderer;
        Mesh currentMesh;
        Material depthMaterial;
        Material debugMaterial;
        bool showDebug;

        public string StatusText { get; private set; } = "tidak ada";

        public bool ShowDebug
        {
            get => showDebug;
            set
            {
                if (showDebug == value) return;
                showDebug = value;
                ApplyMaterial();
            }
        }

        void Awake()
        {
            EnsureComponents();
        }

        void EnsureComponents()
        {
            if (meshFilter == null)
            {
                meshFilter = GetComponent<MeshFilter>();
                if (meshFilter == null) meshFilter = gameObject.AddComponent<MeshFilter>();
            }
            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
                if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.enabled = false;
            }
        }

        bool EnsureMaterials()
        {
            if (depthMaterial == null)
            {
                var shader = Shader.Find(DepthShaderName);
                if (shader == null)
                {
                    if (!warnedMissingDepthShader)
                    {
                        warnedMissingDepthShader = true;
                        Debug.LogWarning("OccluderView: shader Eutopos/OccluderDepth tidak ditemukan.");
                    }
                    return false;
                }
                depthMaterial = new Material(shader);
            }

            if (debugMaterial == null)
            {
                var debugShader = Shader.Find(DebugShaderName);
                if (debugShader == null) debugShader = Shader.Find("Sprites/Default");
                if (debugShader != null)
                {
                    debugMaterial = new Material(debugShader);
                    debugMaterial.SetColor("_Color", DebugColor);
                    if (debugMaterial.HasProperty("_DepthBiasM"))
                        debugMaterial.SetFloat("_DepthBiasM", 0f);
                }
            }
            return true;
        }

        public void SetLoading()
        {
            ClearMesh();
            StatusText = "memuat";
        }

        public void SetFailed()
        {
            ClearMesh();
            StatusText = "gagal";
        }

        public void Clear()
        {
            ClearMesh();
            StatusText = "tidak ada";
        }

        public void Load(OccluderData data)
        {
            EnsureComponents();
            if (data == null || data.PositionsB == null || data.Indices == null || data.PositionsB.Length % 3 != 0)
            {
                SetFailed();
                return;
            }
            if (!EnsureMaterials())
            {
                SetFailed();
                return;
            }

            int vertexCount = data.PositionsB.Length / 3;
            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                int o = i * 3;
                vertices[i] = new Vector3(data.PositionsB[o], data.PositionsB[o + 1], data.PositionsB[o + 2]);
            }

            var mesh = new Mesh
            {
                name = "OccluderMesh",
                indexFormat = IndexFormat.UInt32,
                vertices = vertices,
                triangles = data.Indices,
            };
            mesh.RecalculateBounds();

            ClearMesh();
            currentMesh = mesh;
            meshFilter.sharedMesh = currentMesh;
            ApplyMaterial();
            meshRenderer.enabled = vertexCount > 0 && data.Indices.Length > 0;
            StatusText = "siap";
        }

        void ApplyMaterial()
        {
            if (meshRenderer == null) return;
            var mat = showDebug && debugMaterial != null ? debugMaterial : depthMaterial;
            if (mat != null) meshRenderer.sharedMaterial = mat;
        }

        void ClearMesh()
        {
            if (meshRenderer != null) meshRenderer.enabled = false;
            if (meshFilter != null) meshFilter.sharedMesh = null;
            if (currentMesh != null)
            {
                Destroy(currentMesh);
                currentMesh = null;
            }
        }

        void OnDestroy()
        {
            ClearMesh();
            if (depthMaterial != null) Destroy(depthMaterial);
            if (debugMaterial != null) Destroy(debugMaterial);
        }
    }
}
