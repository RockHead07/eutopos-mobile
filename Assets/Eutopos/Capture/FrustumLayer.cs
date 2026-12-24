using System;
using System.Collections.Generic;
using Eutopos.Core.Capture;
using UnityEngine;
using UnityEngine.Rendering;
using NQuaternion = System.Numerics.Quaternion;
using NVector = System.Numerics.Vector3;

namespace Eutopos.Capture
{
    public sealed class FrustumLayer : MonoBehaviour
    {
        const float Depth = 0.15f;
        static readonly Color32 Green = new Color32(102, 224, 152, 255);
        static readonly Color32 Orange = new Color32(255, 160, 72, 255);
        static readonly Color32 Yellow = new Color32(255, 229, 110, 255);
        static readonly Color32 Blue = new Color32(103, 190, 255, 255);
        static readonly Color32 Gray = new Color32(150, 150, 150, 255);
        static readonly Color32 White = new Color32(255, 255, 255, 255);
        static readonly Color32 Red = new Color32(238, 92, 92, 255);
        static readonly int[] Edges = { 0, 1, 0, 2, 0, 3, 0, 4, 1, 2, 2, 3, 3, 4, 4, 1 };

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> indices = new List<int>();
        Mesh mesh;

        public int FrustumCount => vertices.Count / 5;

        public void Initialize(Material material)
        {
            mesh = new Mesh { name = "Bingkai foto capture" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = gameObject.AddComponent<MeshRenderer>();
            draw.sharedMaterial = material;
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.receiveShadows = false;
        }

        public void Rebuild(
            IReadOnlyList<FrameRecord> mapping,
            IReadOnlyList<FrameRecord> queries,
            OverlaySegments overlay,
            Func<FrameRecord, (NVector Position, NQuaternion Rotation)> mapPoseResolver = null,
            FrameRecord highlight = null,
            IReadOnlyList<FrameRecord> redHighlights = null)
        {
            vertices.Clear();
            colors.Clear();
            indices.Clear();
            int segment = overlay.Current;
            int lastMap = mapping.Count - 1;
            while (lastMap >= 0 && mapping[lastMap].Segment != segment) lastMap--;
            for (int i = 0; i < mapping.Count; i++)
            {
                var photo = mapping[i];
                if (!overlay.Shows(photo.Segment)) continue;
                bool isWhite = Matches(photo, highlight);
                bool isRed = !isWhite && Contains(redHighlights, photo);
                Color32 color = isWhite ? White : isRed ? Red : photo.Segment != segment ? Gray : i == lastMap ? Yellow : segment == 0 ? Green : Orange;
                var pose = mapPoseResolver != null ? mapPoseResolver(photo) : (photo.Position, photo.Rotation);
                Add(photo, pose.Position, pose.Rotation, color);
            }
            foreach (var photo in queries)
                if (overlay.Shows(photo.Segment)) Add(photo, photo.Position, photo.Rotation, photo.Segment == segment ? Blue : Gray);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
        }

        void Add(FrameRecord photo, NVector position, NQuaternion rotation, Color32 color)
        {
            var k = photo.K;
            if (k.Fx <= 0 || k.Fy <= 0 || k.Width <= 0 || k.Height <= 0) return;
            var p = new Vector3(position.X, position.Y, position.Z);
            var q = new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);
            float left = -k.Cx * Depth / k.Fx, right = (k.Width - k.Cx) * Depth / k.Fx;
            float top = k.Cy * Depth / k.Fy, bottom = (k.Cy - k.Height) * Depth / k.Fy;
            int start = vertices.Count;
            vertices.Add(p);
            vertices.Add(p + q * new Vector3(left, top, Depth));
            vertices.Add(p + q * new Vector3(right, top, Depth));
            vertices.Add(p + q * new Vector3(right, bottom, Depth));
            vertices.Add(p + q * new Vector3(left, bottom, Depth));
            for (int i = 0; i < 5; i++) colors.Add(color);
            foreach (int edge in Edges) indices.Add(start + edge);
        }

        static bool Matches(FrameRecord a, FrameRecord b) =>
            b != null && (ReferenceEquals(a, b) || (b.File != null && a.File == b.File));

        static bool Contains(IReadOnlyList<FrameRecord> list, FrameRecord target)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (Matches(target, list[i])) return true;
            return false;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
