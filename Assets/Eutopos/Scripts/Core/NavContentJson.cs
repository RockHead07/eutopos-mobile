using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core
{
    /// <summary>navcontent.json dari NavContent (ekspor editor). Target terikat hanya menyimpan at_point.</summary>
    public static class NavContentJson
    {
        public static string Write(NavContent c)
        {
            var verts = new JArray();
            foreach (var v in c.FloorVerticesG) verts.Add(new JArray(v.X, v.Y, v.Z));
            var tris = new JArray();
            for (int i = 0; i < c.FloorTriangles.Count; i += 3)
                tris.Add(new JArray(c.FloorTriangles[i], c.FloorTriangles[i + 1], c.FloorTriangles[i + 2]));

            var targets = new JArray();
            foreach (var t in c.Targets)
            {
                var o = new JObject { ["id"] = t.Id, ["name"] = t.Name };
                if (t.AtPoint != null) o["at_point"] = t.AtPoint;
                else { o["x"] = t.PositionG.X; o["y"] = t.PositionG.Y; o["z"] = t.PositionG.Z; }
                targets.Add(o);
            }

            var points = new JArray();
            foreach (var p in c.ReferencePoints) points.Add(new JObject { ["id"] = p.Key, ["x"] = p.Value.X, ["y"] = p.Value.Y });

            var root = new JObject
            {
                ["schema"] = NavContent.Schema,
                ["frame"] = "building",
                ["units"] = "m",
                ["agent"] = new JObject
                {
                    ["radius_m"] = c.Agent.RadiusM,
                    ["height_m"] = c.Agent.HeightM,
                    ["step_height_m"] = c.Agent.StepHeightM,
                    ["max_slope_deg"] = c.Agent.MaxSlopeDeg,
                },
                ["floor"] = new JObject { ["vertices"] = verts, ["triangles"] = tris },
                ["targets"] = targets,
                ["reference_points"] = points,
            };
            return root.ToString(Formatting.Indented); // ponytail: Newtonsoft menulis angka invariant
        }
    }
}
