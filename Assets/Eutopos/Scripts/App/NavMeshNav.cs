using System;
using System.Collections.Generic;
using System.Diagnostics;
using Eutopos.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using NumV2 = System.Numerics.Vector2;
using NumV3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Eutopos.App
{
    public enum PlanStatus { Ok, OffMesh, Unreachable }

    /// <summary>
    /// NavMesh dari mesh lantai navcontent, di-bake langsung (NavMeshBuilder) pada asal dunia di kerangka
    /// B dan tidak pernah dipindah. Semua kueri memakai koordinat B, jadi pergeseran BuildingRoot saat
    /// koreksi tidak memengaruhinya (spesifikasi 2026-10-21 bagian 3 dan 8).
    /// </summary>
    public sealed class NavMeshNav : IDisposable
    {
        public const float OnMeshM = 0.3f, UserSnapM = 1.0f;

        // ponytail: satu NavMesh aktif dalam satu waktu, cukup untuk satu area.
        static NavMeshNav current;

        NavMeshDataInstance instance;
        NavMeshQueryFilter filter;
        int agentTypeId;
        readonly NavMeshPath path = new NavMeshPath();

        public int TriangleCount { get; private set; }

        NavMeshNav() { }

        /// <summary>Bake dari konten; null bila bake gagal. NavMesh dari Build sebelumnya selalu dihapus.</summary>
        public static NavMeshNav Build(NavContent content, out float bakeMs)
        {
            current?.Dispose();
            var sw = Stopwatch.StartNew();
            var (vb, tb) = MeshFrames.ToB(content.FloorVerticesG, content.FloorTriangles);
            var verts = new Vector3[vb.Length];
            for (int i = 0; i < vb.Length; i++) verts[i] = Conv.ToUnity(vb[i]);
            var mesh = new Mesh { indexFormat = verts.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = verts;
            mesh.triangles = tb;
            mesh.RecalculateBounds();

            var s = NavMesh.CreateSettings();
            s.agentRadius = content.Agent.RadiusM;
            s.agentHeight = content.Agent.HeightM;
            s.agentClimb = content.Agent.StepHeightM;
            s.agentSlope = content.Agent.MaxSlopeDeg;
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh, transform = Matrix4x4.identity, area = 0 },
            };
            var bounds = mesh.bounds;
            bounds.Expand(2f); // 1 m di setiap sisi
            var data = NavMeshBuilder.BuildNavMeshData(s, sources, bounds, Vector3.zero, Quaternion.identity);
            Release(mesh);
            if (data == null)
            {
                NavMesh.RemoveSettings(s.agentTypeID);
                bakeMs = (float)sw.Elapsed.TotalMilliseconds;
                return null;
            }

            var nav = new NavMeshNav
            {
                instance = NavMesh.AddNavMeshData(data),
                agentTypeId = s.agentTypeID,
                filter = new NavMeshQueryFilter { agentTypeID = s.agentTypeID, areaMask = NavMesh.AllAreas },
            };
            bakeMs = (float)sw.Elapsed.TotalMilliseconds;
            nav.TriangleCount = NavMesh.CalculateTriangulation().indices.Length / 3;
            current = nav;
            return nav;
        }

        public bool IsOnMesh(NumV3 positionG, float maxM = OnMeshM) =>
            NavMesh.SamplePosition(Conv.ToUnity(FrameConvert.GToB(positionG)), out _, maxM, filter);

        /// <summary>Rute dari posisi pengguna (x_B, z_B) ke target di G. Titik pertama adalah posisi pengguna.</summary>
        public PlanStatus Plan(NumV2 userFloor, NumV3 targetG, out Route route)
        {
            route = null;
            if (!NavMesh.SamplePosition(new Vector3(userFloor.X, 0f, userFloor.Y), out var from, UserSnapM, filter))
                return PlanStatus.OffMesh;
            if (!NavMesh.SamplePosition(Conv.ToUnity(FrameConvert.GToB(targetG)), out var to, OnMeshM, filter))
                return PlanStatus.Unreachable;
            if (!NavMesh.CalculatePath(from.position, to.position, filter, path) || path.status != NavMeshPathStatus.PathComplete)
                return PlanStatus.Unreachable;
            var points = new List<NumV2> { userFloor };
            foreach (var c in path.corners) points.Add(new NumV2(c.x, c.z));
            route = new Route(points);
            return PlanStatus.Ok;
        }

        public void Dispose()
        {
            if (instance.valid) instance.Remove();
            if (agentTypeId != 0) NavMesh.RemoveSettings(agentTypeId);
            agentTypeId = 0;
            if (current == this) current = null;
        }

        static void Release(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
