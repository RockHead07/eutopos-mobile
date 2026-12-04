using NUnit.Framework;
using UnityEngine;

namespace Eutopos.App.Tests
{
    public class EditorSimulatorTests
    {
        [Test]
        public void AlignIdentityMakesTheBuildingFrameTheWorld()
        {
            var go = new GameObject("ctl");
            var root = new GameObject("BuildingRoot").transform;
            root.SetPositionAndRotation(new Vector3(3, 1, -2), Quaternion.Euler(0, 40, 0));
            var cam = new GameObject("cam").transform;
            cam.SetPositionAndRotation(new Vector3(2, 1.3f, 5), Quaternion.identity);
            try
            {
                var ctl = go.AddComponent<BuildingRootController>();
                ctl.BuildingRoot = root;
                ctl.AlignIdentity();
                Assert.That(ctl.HasAlignment, Is.True);
                Assert.That(ctl.TryUserPoseB(cam, out var posB, out var yawB), Is.True);
                Assert.That(posB, Is.EqualTo(new System.Numerics.Vector3(2, 1.3f, 5)));
                Assert.That(yawB, Is.EqualTo(0f).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(root.gameObject);
                Object.DestroyImmediate(cam.gameObject);
            }
        }

        [Test]
        public void StepWalksAlongTheViewOnTheFloorPlane()
        {
            // menghadap +X (yaw 90), tekan maju 1 detik pada 1,4 m/s: x bertambah 1,4, tinggi mata tetap
            var p = EditorSimulator.Step(new Vector3(0, 1.3f, 0), 90f, new Vector2(0, 1), 1f, 1.4f);
            Assert.That(p.x, Is.EqualTo(1.4f).Within(1e-4f));
            Assert.That(p.z, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(p.y, Is.EqualTo(EditorSimulator.EyeHeightM));
        }

        [Test]
        public void StepStrafesToTheRight()
        {
            var p = EditorSimulator.Step(Vector3.zero, 0f, new Vector2(1, 0), 0.5f, 2f);
            Assert.That(p.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(p.z, Is.EqualTo(0f).Within(1e-4f));
        }
    }
}
