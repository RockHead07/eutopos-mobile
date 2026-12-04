using System;
using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class MeshFramesTests
    {
        [Test]
        public void ToBSwapsAxesAndFlipsWindingSoTheFloorFacesUp()
        {
            var (v, t) = MeshFrames.ToB(new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) }, new[] { 0, 1, 2 });
            Assert.That(v, Is.EqualTo(new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1) }));
            // Konvensi Unity: muka depan searah jarum jam, sehingga cross(b - a, c - a) menunjuk ke penonton.
            var n = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);
            Assert.That(n.Y, Is.GreaterThan(0f));
        }

        [Test]
        public void ToGUndoesToB()
        {
            var g = new[] { new Vector3(0, 0, 0), new Vector3(2, 0, 0.1f), new Vector3(2, 3, 0), new Vector3(0, 3, 0) };
            var tris = new[] { 0, 1, 2, 0, 2, 3 };
            var (vb, tb) = MeshFrames.ToB(g, tris);
            var (vg, tg) = MeshFrames.ToG(vb, tb);
            Assert.That(vg, Is.EqualTo(g));
            Assert.That(tg, Is.EqualTo(tris));
        }

        [Test]
        public void ToBRejectsAPartialTriangle()
        {
            Assert.Throws<ArgumentException>(() => MeshFrames.ToB(new[] { Vector3.Zero, Vector3.UnitX }, new[] { 0, 1 }));
        }
    }
}
