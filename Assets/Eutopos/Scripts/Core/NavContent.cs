using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core
{
    public readonly struct NavAgent
    {
        public readonly float RadiusM, HeightM, StepHeightM, MaxSlopeDeg;

        public NavAgent(float radiusM, float heightM, float stepHeightM, float maxSlopeDeg)
        {
            RadiusM = radiusM; HeightM = heightM; StepHeightM = stepHeightM; MaxSlopeDeg = maxSlopeDeg;
        }
    }

    public sealed class NavContentTarget
    {
        public string Id { get; }
        public string Name { get; }
        /// <summary>Posisi di G. Untuk target terikat diturunkan dari titik ukurnya (z = 0).</summary>
        public Vector3 PositionG { get; }
        /// <summary>ID titik ukur untuk target terikat; null untuk target bebas.</summary>
        public string AtPoint { get; }

        internal NavContentTarget(string id, string name, Vector3 positionG, string atPoint)
        {
            Id = id; Name = name; PositionG = positionG; AtPoint = atPoint;
        }
    }

    /// <summary>Isi navcontent.json dalam kerangka G (spesifikasi 2026-10-21 bagian 5).</summary>
    public sealed class NavContent
    {
        public const int Schema = 1;

        public NavAgent Agent { get; private set; }
        public IReadOnlyList<Vector3> FloorVerticesG { get; private set; }
        /// <summary>Indeks datar, tiga per segitiga, berlawanan jarum jam dilihat dari +z G.</summary>
        public IReadOnlyList<int> FloorTriangles { get; private set; }
        public IReadOnlyList<NavContentTarget> Targets { get; private set; }
        public IReadOnlyDictionary<string, Vector2> ReferencePoints { get; private set; }

        NavContent() { }

        /// <summary>Konten dari JSON. Bentuk apa pun yang rusak menjadi FormatException.</summary>
        public static NavContent Parse(string json)
        {
            try { return ParseChecked(json); }
            catch (FormatException) { throw; }
            catch (Exception e) { throw new FormatException("navcontent rusak: " + e.Message, e); }
        }

        public static NavContent Create(
            NavAgent agent,
            IReadOnlyList<Vector3> floorVerticesG,
            IReadOnlyList<int> floorTriangles,
            IReadOnlyList<(string id, string name, Vector3? positionG, string atPoint)> targets,
            IReadOnlyDictionary<string, Vector2> referencePoints)
        {
            CheckAgent(agent);
            CheckFloor(floorVerticesG, floorTriangles);
            var points = new Dictionary<string, Vector2>(referencePoints);
            return new NavContent
            {
                Agent = agent,
                FloorVerticesG = new List<Vector3>(floorVerticesG),
                FloorTriangles = new List<int>(floorTriangles),
                Targets = BuildTargets(targets, points),
                ReferencePoints = points,
            };
        }

        public static bool Arrived(Vector2 user, Vector2 target, float radiusM = 1.0f) =>
            Vector2.Distance(user, target) < radiusM;

        static NavContent ParseChecked(string json)
        {
            JObject root;
            try { root = JObject.Parse(json); }
            catch (JsonReaderException e) { throw new FormatException("navcontent bukan JSON: " + e.Message); }

            if (root["schema"]?.Type != JTokenType.Integer || (int)root["schema"] != Schema)
                throw new FormatException("schema harus " + Schema);
            if ((string)root["frame"] != "building") throw new FormatException("frame harus \"building\"");
            if ((string)root["units"] != "m") throw new FormatException("units harus \"m\"");

            if (!(root["agent"] is JObject a)) throw new FormatException("agent harus objek");
            var agent = new NavAgent(Num(a, "radius_m", "agent"), Num(a, "height_m", "agent"),
                Num(a, "step_height_m", "agent"), Num(a, "max_slope_deg", "agent"));

            if (!(root["floor"] is JObject floor)) throw new FormatException("floor harus objek");
            var verts = new List<Vector3>();
            if (!(floor["vertices"] is JArray va)) throw new FormatException("floor.vertices kosong");
            for (int i = 0; i < va.Count; i++)
            {
                if (!(va[i] is JArray v) || v.Count != 3 || !AllNumbers(v))
                    throw new FormatException($"floor.vertices {i}: harus 3 angka");
                verts.Add(new Vector3((float)v[0], (float)v[1], (float)v[2]));
            }
            var tris = new List<int>();
            if (!(floor["triangles"] is JArray ta)) throw new FormatException("floor.triangles kosong");
            for (int i = 0; i < ta.Count; i++)
            {
                if (!(ta[i] is JArray t) || t.Count != 3) throw new FormatException($"segitiga {i}: harus 3 indeks");
                foreach (var k in t)
                {
                    if (k.Type != JTokenType.Integer) throw new FormatException($"segitiga {i}: indeks {k} bukan bilangan bulat");
                    tris.Add((int)k);
                }
            }

            var points = new Dictionary<string, Vector2>();
            if (!(root["reference_points"] is JArray pa)) throw new FormatException("reference_points harus daftar");
            foreach (var pt in pa)
            {
                string id = (string)pt["id"];
                if (string.IsNullOrEmpty(id)) throw new FormatException("titik ukur tanpa id");
                if (points.ContainsKey(id)) throw new FormatException("id titik ukur ganda: " + id);
                points[id] = new Vector2(Num((JObject)pt, "x", "titik ukur " + id), Num((JObject)pt, "y", "titik ukur " + id));
            }

            var targets = new List<(string, string, Vector3?, string)>();
            if (!(root["targets"] is JArray tg)) throw new FormatException("targets harus daftar");
            foreach (JObject t in tg)
            {
                string id = (string)t["id"];
                bool hasXyz = t["x"] != null || t["y"] != null || t["z"] != null;
                if (hasXyz && t["at_point"] != null)
                    throw new FormatException($"target {id}: isi tepat salah satu dari x,y,z atau at_point");
                Vector3? pos = null;
                if (hasXyz)
                {
                    string where = "target " + id;
                    pos = new Vector3(Num(t, "x", where), Num(t, "y", where), Num(t, "z", where));
                }
                targets.Add((id, (string)t["name"], pos, (string)t["at_point"]));
            }

            return Create(agent, verts, tris, targets, points);
        }

        static List<NavContentTarget> BuildTargets(
            IReadOnlyList<(string id, string name, Vector3? positionG, string atPoint)> targets,
            IReadOnlyDictionary<string, Vector2> points)
        {
            var list = new List<NavContentTarget>();
            var ids = new HashSet<string>();
            foreach (var (id, name, pos, atPoint) in targets)
            {
                if (string.IsNullOrEmpty(id)) throw new FormatException("target tanpa id");
                if (!ids.Add(id)) throw new FormatException("id target ganda: " + id);
                if (string.IsNullOrEmpty(name)) throw new FormatException($"target {id}: name kosong");
                bool bound = !string.IsNullOrEmpty(atPoint);
                if (pos.HasValue == bound)
                    throw new FormatException($"target {id}: isi tepat salah satu dari x,y,z atau at_point");
                if (bound)
                {
                    if (!points.TryGetValue(atPoint, out var p))
                        throw new FormatException($"target {id}: at_point {atPoint} tidak ada di reference_points");
                    list.Add(new NavContentTarget(id, name, new Vector3(p.X, p.Y, 0f), atPoint));
                }
                else list.Add(new NavContentTarget(id, name, pos.Value, null));
            }
            return list;
        }

        static void CheckAgent(NavAgent a)
        {
            if (!(a.RadiusM > 0)) throw new FormatException("agent.radius_m harus angka positif");
            if (!(a.HeightM > 0)) throw new FormatException("agent.height_m harus angka positif");
            if (!(a.StepHeightM > 0)) throw new FormatException("agent.step_height_m harus angka positif");
            if (!(a.MaxSlopeDeg > 0)) throw new FormatException("agent.max_slope_deg harus angka positif");
        }

        static void CheckFloor(IReadOnlyList<Vector3> verts, IReadOnlyList<int> tris)
        {
            if (verts.Count == 0) throw new FormatException("floor.vertices kosong");
            if (tris.Count == 0) throw new FormatException("floor.triangles kosong");
            if (tris.Count % 3 != 0) throw new FormatException("floor.triangles harus kelipatan 3");
            for (int i = 0; i < tris.Count; i += 3)
            {
                for (int j = 0; j < 3; j++)
                    if (tris[i + j] < 0 || tris[i + j] >= verts.Count)
                        throw new FormatException($"segitiga {i / 3}: indeks {tris[i + j]} di luar {verts.Count} titik");
                if (tris[i] == tris[i + 1] || tris[i + 1] == tris[i + 2] || tris[i] == tris[i + 2])
                    throw new FormatException($"segitiga {i / 3}: titik sama");
            }
        }

        static bool AllNumbers(JArray a)
        {
            foreach (var v in a) if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float) return false;
            return true;
        }

        static float Num(JObject o, string key, string where)
        {
            var v = o[key];
            if (v == null || (v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                throw new FormatException($"{where}: {key} bukan angka");
            float f = (float)v;
            if (float.IsNaN(f) || float.IsInfinity(f)) throw new FormatException($"{where}: {key} bukan angka");
            return f;
        }
    }
}
