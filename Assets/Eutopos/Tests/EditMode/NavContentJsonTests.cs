using System;
using System.Globalization;
using System.Numerics;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class NavContentJsonTests
    {
        [Test]
        public void WriteThenParseRoundTrips()
        {
            var c = NavContent.Parse(NavContentTests.Good);
            var again = NavContent.Parse(NavContentJson.Write(c));
            Assert.That(again.Agent.StepHeightM, Is.EqualTo(c.Agent.StepHeightM));
            Assert.That(again.FloorVerticesG, Is.EqualTo(c.FloorVerticesG));
            Assert.That(again.FloorTriangles, Is.EqualTo(c.FloorTriangles));
            Assert.That(again.Targets[0].PositionG, Is.EqualTo(c.Targets[0].PositionG));
            Assert.That(again.Targets[1].AtPoint, Is.EqualTo("P02"));
            Assert.That(again.ReferencePoints, Is.EqualTo(c.ReferencePoints));
        }

        [Test]
        public void WriteDoesNotStorePositionsForPointBoundTargets()
        {
            var t = (JObject)JObject.Parse(NavContentJson.Write(NavContent.Parse(NavContentTests.Good)))["targets"][1];
            Assert.That(t["at_point"].ToString(), Is.EqualTo("P02"));
            Assert.That(t["x"], Is.Null);
            Assert.That(t["y"], Is.Null);
            Assert.That(t["z"], Is.Null);
        }

        [Test]
        public void WriteUsesDotDecimalsUnderIndonesianCulture()
        {
            var old = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("id-ID");
                var s = NavContentJson.Write(NavContent.Parse(NavContentTests.Good));
                StringAssert.Contains("0.25", s);
                StringAssert.DoesNotContain("0,25", s);
            }
            finally { CultureInfo.CurrentCulture = old; }
        }

        [Test]
        public void CsvReadsPointsAndIgnoresTheBom()
        {
            var p = ReferencePointsCsv.Parse("﻿point,x_m,y_m\r\nP01,1.0,0.5\r\nP02,-2,3.25\r\n");
            Assert.That(p.Count, Is.EqualTo(2));
            Assert.That(p["P01"], Is.EqualTo(new Vector2(1f, 0.5f)));
            Assert.That(p["P02"], Is.EqualTo(new Vector2(-2f, 3.25f)));
        }

        [Test]
        public void CsvCommaDecimalNamesTheLine()
        {
            var e = Assert.Throws<FormatException>(() => ReferencePointsCsv.Parse("point,x_m,y_m\nP01,1,5,0.5\n"));
            StringAssert.Contains("baris 2", e.Message);
        }

        [Test]
        public void CsvWithoutTheColumnsIsRejected()
        {
            var e = Assert.Throws<FormatException>(() => ReferencePointsCsv.Parse("a,b\n1,2\n"));
            StringAssert.Contains("point", e.Message);
        }

        [Test]
        public void MapCloudParsesPointsColorsAndCameras()
        {
            var m = MapCloud.Parse(@"{""area_id"":""a"",""map_version"":1,""frame"":""building"",""units"":""m"",
              ""points"":[[1,2,3,255,0,10]],""cameras"":[[0,0,1.3]]}");
            Assert.That(m.PositionsG, Is.EqualTo(new[] { new Vector3(1, 2, 3) }));
            Assert.That(m.ColorsRgb, Is.EqualTo(new byte[] { 255, 0, 10 }));
            Assert.That(m.CamerasG, Is.EqualTo(new[] { new Vector3(0, 0, 1.3f) }));
        }
    }
}
