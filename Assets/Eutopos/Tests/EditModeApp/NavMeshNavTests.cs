using System.Collections.Generic;
using Eutopos.Core;
using NUnit.Framework;
using UnityEngine.AI;
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

namespace Eutopos.App.Tests
{
    public class NavMeshNavTests
    {
        static readonly NavAgent Agent = new NavAgent(0.25f, 1.8f, 0.2f, 10f);
        NavMeshNav nav;

        [TearDown]
        public void TearDown()
        {
            nav?.Dispose();
            nav = null;
        }

        // Persegi panjang di bidang lantai G (z = 0), berlawanan jarum jam dari atas.
        static void Rect(List<V3> v, List<int> t, float x0, float y0, float x1, float y1)
        {
            int b = v.Count;
            v.Add(new V3(x0, y0, 0)); v.Add(new V3(x1, y0, 0)); v.Add(new V3(x1, y1, 0)); v.Add(new V3(x0, y1, 0));
            t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }

        // Lantai L: 0..6 x 0..2 dan 4..6 x 2..6; pulau 10..12 x 0..2 bila island.
        static NavContent L(bool island = false, params (string id, V2 p)[] extraPoints)
        {
            var v = new List<V3>();
            var t = new List<int>();
            Rect(v, t, 0, 0, 6, 2);
            Rect(v, t, 4, 2, 6, 6);
            if (island) Rect(v, t, 10, 0, 12, 2);
            var points = new Dictionary<string, V2> { ["P01"] = new V2(1, 1), ["P02"] = new V2(5, 5) };
            foreach (var (id, p) in extraPoints) points[id] = p;
            var targets = new List<(string, string, V3?, string)>
            {
                ("T01", "Ujung L", new V3(5, 5, 0), null),
                ("T02", "Uji P02", null, "P02"),
            };
            if (island) targets.Add(("T09", "Pulau", new V3(11, 1, 0), null));
            return NavContent.Create(Agent, v, t, targets, points);
        }

        static bool InsideL(V2 p, float margin) =>
            (p.X >= -margin && p.X <= 6 + margin && p.Y >= -margin && p.Y <= 2 + margin) ||
            (p.X >= 4 - margin && p.X <= 6 + margin && p.Y >= 2 - margin && p.Y <= 6 + margin);

        [Test]
        public void ContentFromTheGFrameBakesANonEmptyNavMesh()
        {
            nav = NavMeshNav.Build(L(), out float ms);
            Assert.That(nav, Is.Not.Null);
            Assert.That(nav.TriangleCount, Is.GreaterThan(0));
            Assert.That(ms, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void RouteTurnsTheCornerInsideTheFloor()
        {
            nav = NavMeshNav.Build(L(), out _);
            Assert.That(nav.Plan(new V2(1, 1), new V3(5, 5, 0), out var r), Is.EqualTo(PlanStatus.Ok));
            Assert.That(r.Points.Count, Is.GreaterThanOrEqualTo(3));
            foreach (var p in r.Points) Assert.That(InsideL(p, 0.01f), Is.True, p.ToString());
            Assert.That(r.LengthM, Is.GreaterThan(V2.Distance(new V2(1, 1), new V2(5, 5)))); // berbelok, bukan memotong
        }

        [Test]
        public void UserHalfAMetreOffTheFloorStillGetsARoute()
        {
            nav = NavMeshNav.Build(L(), out _);
            Assert.That(nav.Plan(new V2(1, 2.5f), new V3(5, 5, 0), out var r), Is.EqualTo(PlanStatus.Ok));
            Assert.That(r, Is.Not.Null);
        }

        [Test]
        public void UserTwoMetresOffTheFloorIsOffMesh()
        {
            nav = NavMeshNav.Build(L(), out _);
            Assert.That(nav.Plan(new V2(1, 4), new V3(5, 5, 0), out var r), Is.EqualTo(PlanStatus.OffMesh));
            Assert.That(r, Is.Null);
        }

        [Test]
        public void TargetOnAnIslandIsUnreachable()
        {
            nav = NavMeshNav.Build(L(island: true), out _);
            Assert.That(nav.Plan(new V2(1, 1), new V3(11, 1, 0), out var r), Is.EqualTo(PlanStatus.Unreachable));
            Assert.That(r, Is.Null);
        }

        [Test]
        public void BuildingTwiceDoesNotStackNavMeshes()
        {
            nav = NavMeshNav.Build(L(), out _);
            int once = NavMesh.CalculateTriangulation().vertices.Length;
            nav = NavMeshNav.Build(L(), out _);
            Assert.That(NavMesh.CalculateTriangulation().vertices.Length, Is.EqualTo(once));
        }

        [Test]
        public void DisposeRemovesTheNavMesh()
        {
            NavMeshNav.Build(L(), out _).Dispose();
            Assert.That(NavMesh.CalculateTriangulation().vertices.Length, Is.EqualTo(0));
        }

        [Test]
        public void IsOnMeshUsesTheGFrame()
        {
            nav = NavMeshNav.Build(L(), out _);
            Assert.That(nav.IsOnMesh(new V3(5, 5, 0)), Is.True);
            Assert.That(nav.IsOnMesh(new V3(1, 4, 0)), Is.False);
        }

        [Test]
        public void ChecksNameTargetsAndPointsOffTheFloor()
        {
            var c = L(false, ("P03", new V2(1, 4)));
            nav = NavMeshNav.Build(c, out _);
            var errors = NavContentChecks.Check(c, nav);
            Assert.That(errors, Has.Some.Contains("P03"));
        }

        [Test]
        public void ChecksNameUnreachableTargets()
        {
            var c = L(island: true);
            nav = NavMeshNav.Build(c, out _);
            Assert.That(NavContentChecks.Check(c, nav), Has.Some.Contains("T09"));
        }

        [Test]
        public void ChecksPassForGoodContent()
        {
            var c = L();
            nav = NavMeshNav.Build(c, out _);
            Assert.That(NavContentChecks.Check(c, nav), Is.Empty);
        }
    }
}
