using System.Collections.Generic;
using Eutopos.Core;
using NumV2 = System.Numerics.Vector2;
using NumV3 = System.Numerics.Vector3;

namespace Eutopos.App
{
    /// <summary>Pemeriksaan ekspor (spesifikasi 2026-10-21 bagian 6c): kosong berarti konten layak dipasang.</summary>
    public static class NavContentChecks
    {
        public static List<string> Check(NavContent content, NavMeshNav nav)
        {
            var errors = new List<string>();
            string startId = null;
            NumV2 start = default;
            foreach (var p in content.ReferencePoints)
            {
                if (!nav.IsOnMesh(new NumV3(p.Value.X, p.Value.Y, 0f)))
                    errors.Add($"titik ukur {p.Key} di luar NavMesh (lebih dari {NavMeshNav.OnMeshM} m)");
                else if (startId == null) { startId = p.Key; start = p.Value; }
            }
            foreach (var t in content.Targets)
            {
                if (!nav.IsOnMesh(t.PositionG))
                {
                    errors.Add($"target {t.Id} di luar NavMesh (lebih dari {NavMeshNav.OnMeshM} m)");
                    continue;
                }
                if (startId == null) { startId = t.Id; start = new NumV2(t.PositionG.X, t.PositionG.Y); }
                if (nav.Plan(start, t.PositionG, out _) != PlanStatus.Ok)
                    errors.Add($"target {t.Id} tidak terjangkau dari {startId}");
            }
            return errors;
        }
    }
}
