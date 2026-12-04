using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class NavContentTests
    {
        // Lantai 4 x 3 m; T01 bebas, T02 terikat ke titik ukur P02
        internal const string Good = @"{""schema"":1,""frame"":""building"",""units"":""m"",
 ""agent"":{""radius_m"":0.25,""height_m"":1.8,""step_height_m"":0.2,""max_slope_deg"":10},
 ""floor"":{""vertices"":[[0,0,0],[4,0,0],[4,3,0],[0,3,0]],""triangles"":[[0,1,2],[0,2,3]]},
 ""targets"":[{""id"":""T01"",""name"":""Pintu Lab"",""x"":3.2,""y"":1.1,""z"":0},
              {""id"":""T02"",""name"":""Uji P02"",""at_point"":""P02""}],
 ""reference_points"":[{""id"":""P01"",""x"":1,""y"":0.5},{""id"":""P02"",""x"":3,""y"":2.5}]}";

        [Test]
        public void ParseReadsAgentFloorTargetsAndPoints()
        {
            var c = NavContent.Parse(Good);
            Assert.That(c.Agent.RadiusM, Is.EqualTo(0.25f));
            Assert.That(c.Agent.HeightM, Is.EqualTo(1.8f));
            Assert.That(c.FloorVerticesG.Count, Is.EqualTo(4));
            Assert.That(c.FloorTriangles, Is.EqualTo(new[] { 0, 1, 2, 0, 2, 3 }));
            Assert.That(c.Targets[0].AtPoint, Is.Null);
            Assert.That(c.Targets[0].PositionG, Is.EqualTo(new Vector3(3.2f, 1.1f, 0f)));
            Assert.That(c.Targets[1].AtPoint, Is.EqualTo("P02"));
            Assert.That(c.Targets[1].Name, Is.EqualTo("Uji P02"));
            Assert.That(c.Targets[1].PositionG, Is.EqualTo(new Vector3(3f, 2.5f, 0f)));
            Assert.That(c.ReferencePoints["P01"], Is.EqualTo(new Vector2(1f, 0.5f)));
        }

        [TestCase(@"""schema"":1", @"""schema"":2", "schema")]
        [TestCase(@"""frame"":""building""", @"""frame"":""model""", "frame")]
        [TestCase(@"""units"":""m""", @"""units"":""cm""", "units")]
        [TestCase(@"""radius_m"":0.25", @"""radius_m"":0", "radius_m")]
        [TestCase(@"[[0,1,2],[0,2,3]]", @"[[0,1,9],[0,2,3]]", "indeks")]
        [TestCase(@"[[0,1,2],[0,2,3]]", @"[[0,0,1],[0,2,3]]", "sama")]
        [TestCase(@"[[0,1,2],[0,2,3]]", @"[]", "triangles")]
        [TestCase(@"[4,0,0]", @"[4,0]", "vertices")]
        [TestCase(@"""id"":""T02""", @"""id"":""T01""", "ganda")]
        [TestCase(@"""at_point"":""P02""", @"""at_point"":""P09""", "P09")]
        [TestCase(@"""at_point"":""P02""", @"""at_point"":""P02"",""x"":1", "salah satu")]
        [TestCase(@"{""id"":""P02"",""x"":3", @"{""id"":""P01"",""x"":3", "ganda")]
        [TestCase(@"""name"":""Pintu Lab""", @"""name"":""""", "name")]
        public void ParseRejectsWithReason(string from, string to, string words)
        {
            var json = Good.Replace(from, to);
            Assert.That(json, Is.Not.EqualTo(Good), "kasus uji tidak mengubah apa pun");
            var e = Assert.Throws<FormatException>(() => NavContent.Parse(json));
            StringAssert.Contains(words, e.Message);
        }

        [Test]
        public void ParseRejectsNonJson()
        {
            Assert.Throws<FormatException>(() => NavContent.Parse("{bukan json"));
        }

        [Test]
        public void CreateValidatesLikeParse()
        {
            var points = new Dictionary<string, Vector2> { ["P01"] = new Vector2(1, 1) };
            var e = Assert.Throws<FormatException>(() => NavContent.Create(
                new NavAgent(0.25f, 1.8f, 0.2f, 10f),
                new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY },
                new[] { 0, 1, 2 },
                new[] { ("T01", "Uji", (Vector3?)null, "P09") },
                points));
            StringAssert.Contains("P09", e.Message);
        }

        [Test]
        public void ArrivalUsesAStrictRadius()
        {
            Assert.That(NavContent.Arrived(new Vector2(0.99f, 0), Vector2.Zero), Is.True);
            Assert.That(NavContent.Arrived(new Vector2(1.0f, 0), Vector2.Zero), Is.False);
        }

        [Test]
        public void RouteLengthIsTheSumOfSegments()
        {
            var r = new Route(new List<Vector2> { new Vector2(0, 0), new Vector2(3, 0), new Vector2(3, 4) });
            Assert.That(r.LengthM, Is.EqualTo(7f).Within(1e-5f));
        }
    }
}
