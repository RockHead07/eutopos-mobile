using System.Collections.Generic;
using Eutopos.App;
using Eutopos.Core;
using NUnit.Framework;
using UnityEngine;
using NumV2 = System.Numerics.Vector2;
using NumV3 = System.Numerics.Vector3;

namespace Eutopos.EditorTools.Tests
{
    public class AreaExportTests
    {
        static readonly NavAgent Agent = new NavAgent(0.25f, 1.8f, 0.2f, 10f);
        static readonly Dictionary<string, NumV2> Points = new Dictionary<string, NumV2>
        {
            ["P01"] = new NumV2(1f, 0.5f),
            ["P02"] = new NumV2(3f, 2.5f),
        };

        GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("AreaRoot");
            var floor = new GameObject("Floor");
            floor.transform.SetParent(root.transform, false);
            new GameObject("Targets").transform.SetParent(root.transform, false);

            // Lantai 4 x 3 m digambar di B, dibuat dari persegi G berlawanan jarum jam lewat konversi yang sama
            var g = new[] { new NumV3(0, 0, 0), new NumV3(4, 0, 0), new NumV3(4, 3, 0), new NumV3(0, 3, 0) };
            var (vb, tb) = MeshFrames.ToB(g, new[] { 0, 1, 2, 0, 2, 3 });
            var verts = new Vector3[vb.Length];
            for (int i = 0; i < vb.Length; i++) verts[i] = new Vector3(vb[i].X, vb[i].Y, vb[i].Z);
            var quad = new GameObject("Quad");
            quad.transform.SetParent(floor.transform, false);
            quad.AddComponent<MeshFilter>().sharedMesh = new Mesh { vertices = verts, triangles = tb };
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        NavTargetMarker Marker(string id, Vector3 positionB, string atPoint = null)
        {
            var go = new GameObject(id);
            go.transform.SetParent(root.transform.Find("Targets"), false);
            go.transform.localPosition = positionB;
            var m = go.AddComponent<NavTargetMarker>();
            m.Id = id;
            m.DisplayName = "Tujuan " + id;
            m.AtPoint = atPoint;
            return m;
        }

        [Test]
        public void ExportWritesAtPointForBoundMarkersNotTheirPosition()
        {
            Marker("T02", new Vector3(9, 0, 9), "P02");
            var c = AreaExport.Build(root.transform, Agent, Points, out var errors);
            Assert.That(errors, Is.Empty);
            Assert.That(c.Targets[0].AtPoint, Is.EqualTo("P02"));
            Assert.That(c.Targets[0].PositionG, Is.EqualTo(new NumV3(3f, 2.5f, 0f)));
            var written = Newtonsoft.Json.Linq.JObject.Parse(NavContentJson.Write(c))["targets"][0];
            Assert.That(written["x"], Is.Null);
        }

        [Test]
        public void ExportConvertsFloorFromBToG()
        {
            Marker("T01", new Vector3(3.2f, 0, 1.1f)); // B (x, y, z) = G (x, z, y)
            var c = AreaExport.Build(root.transform, Agent, Points, out var errors);
            Assert.That(errors, Is.Empty);
            foreach (var v in c.FloorVerticesG) Assert.That(v.Z, Is.EqualTo(0f));
            Assert.That(c.Targets[0].PositionG, Is.EqualTo(new NumV3(3.2f, 1.1f, 0f)));
            using (var nav = NavMeshNav.Build(c, out _)) Assert.That(nav.TriangleCount, Is.GreaterThan(0));
        }

        [Test]
        public void ExportRefusesWhenChecksFail()
        {
            Marker("T09", new Vector3(10, 0, 10));
            var c = AreaExport.Build(root.transform, Agent, Points, out var errors);
            Assert.That(c, Is.Null);
            Assert.That(errors, Has.Some.Contains("T09"));
        }

        [Test]
        public void ExportWithoutFloorNamesTheProblem()
        {
            Object.DestroyImmediate(root.transform.Find("Floor").GetChild(0).gameObject);
            var c = AreaExport.Build(root.transform, Agent, Points, out var errors);
            Assert.That(c, Is.Null);
            Assert.That(errors, Has.Some.Contains("floor"));
        }
    }
}
