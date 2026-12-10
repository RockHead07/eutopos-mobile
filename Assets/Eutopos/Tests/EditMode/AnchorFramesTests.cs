using System;
using System.Collections.Generic;
using System.Numerics;
using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class AnchorFramesTests
    {
        [Test]
        public void ToLocalThenResolve_UnchangedAnchor_ReturnsOriginalPose()
        {
            var anchor = (
                new Vector3(1.5f, -0.4f, 3.2f),
                Quaternion.CreateFromYawPitchRoll(0.7f, -0.2f, 0.1f));
            var photo = (
                new Vector3(2.8f, 0.1f, 4.9f),
                Quaternion.CreateFromYawPitchRoll(-0.5f, 0.3f, -0.15f));

            var local = AnchorFrames.ToLocal(anchor, photo);
            var resolved = AnchorFrames.Resolve(anchor, local);

            Assert.That(Vector3.Distance(resolved.Position, photo.Item1), Is.LessThan(1e-4f));
            float dot = Math.Abs(Quaternion.Dot(Quaternion.Normalize(resolved.Rotation), Quaternion.Normalize(photo.Item2)));
            Assert.That(dot, Is.GreaterThan(1f - 1e-4f));
        }

        [Test]
        public void Resolve_AnchorShiftsAndRotatesYaw10Deg_PhotoOrbitsAnchor()
        {
            var anchorCreated = (Vector3.Zero, Quaternion.Identity);
            var photoCreated = (new Vector3(0f, 0f, 2f), Quaternion.Identity);
            var local = AnchorFrames.ToLocal(anchorCreated, photoCreated);

            float rad = 10f * (float)(Math.PI / 180.0);
            var yaw10 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rad);
            var anchorNow = (new Vector3(1f, 0f, 0f), yaw10);

            var resolved = AnchorFrames.Resolve(anchorNow, local);

            // Hitungan manual: (0,0,2) diputar yaw 10 derajat -> (2*sin(10), 0, 2*cos(10)), lalu geser + (1,0,0).
            var expectedPos = new Vector3(1f + 2f * (float)Math.Sin(rad), 0f, 2f * (float)Math.Cos(rad));
            Assert.That(resolved.Position.X, Is.EqualTo(expectedPos.X).Within(1e-4f));
            Assert.That(resolved.Position.Y, Is.EqualTo(expectedPos.Y).Within(1e-4f));
            Assert.That(resolved.Position.Z, Is.EqualTo(expectedPos.Z).Within(1e-4f));
            float dot = Math.Abs(Quaternion.Dot(Quaternion.Normalize(resolved.Rotation), Quaternion.Normalize(yaw10)));
            Assert.That(dot, Is.GreaterThan(1f - 1e-4f));
        }

        [Test]
        public void ChooseAnchor_PicksNearestWithinRadiusOrNull()
        {
            var anchors = new List<(string Id, Vector3 Position)>
            {
                ("a1", new Vector3(0f, 0f, 0f)),
                ("a2", new Vector3(1.5f, 0.5f, 0f)),
                ("a3", new Vector3(5.0f, 0f, 0f)),
            };

            string hit = AnchorFrames.ChooseAnchor(new Vector3(1.2f, 0.3f, 0.2f), anchors, 2.0f);
            Assert.That(hit, Is.EqualTo("a2"));

            string miss = AnchorFrames.ChooseAnchor(new Vector3(10f, 0f, 0f), anchors, 2.0f);
            Assert.That(miss, Is.Null);

            string uncapped = AnchorFrames.ChooseAnchor(new Vector3(10f, 0f, 0f), anchors, float.PositiveInfinity);
            Assert.That(uncapped, Is.EqualTo("a3"));
        }

        [Test]
        public void Displacement_Yaw90Degrees_Returns90()
        {
            var created = (new Vector3(1f, 2f, 3f), Quaternion.Identity);
            var rot90 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(Math.PI / 2.0));
            var now = (new Vector3(4f, 6f, 3f), rot90);

            var disp = AnchorFrames.Displacement(created, now);

            Assert.That(disp.Meters, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(disp.Degrees, Is.EqualTo(90f).Within(0.01f));
        }

        [Test]
        public void YawDifferenceDeg_WrapsAround180AndIgnoresSmallPitch()
        {
            var qA = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 170f * (float)(Math.PI / 180.0));
            var qB = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -170f * (float)(Math.PI / 180.0));
            Assert.That(AnchorFrames.YawDifferenceDeg(qA, qB), Is.EqualTo(20f).Within(0.05f));
        }
    }
}
