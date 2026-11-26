using System.IO;
using System.Numerics;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    /// <summary>
    /// Kasus paritas penyelarasan 4-DoF, disalin byte demi byte dari eutopos-vps
    /// tests/fixtures/align4dof_cases.json. Server menghitung konsensus multi-frame dengan port Python dari
    /// Aligner4Dof dan FrameConvert; tes ini memastikan port itu memberi hasil yang sama dengan kode aplikasi.
    /// </summary>
    public class Align4DofParityTests
    {
        static JObject Fixture() => JObject.Parse(File.ReadAllText(
            Path.Combine(UnityEngine.Application.dataPath, "Eutopos/Tests/EditMode/align4dof_cases.json")));

        static Vector3 V(JToken t) => new Vector3((float)t[0], (float)t[1], (float)t[2]);
        static Quaternion Q(JToken t) => new Quaternion((float)t[0], (float)t[1], (float)t[2], (float)t[3]);

        [Test]
        public void EveryServerCaseMatchesAligner4DofSolve()
        {
            var cases = (JArray)Fixture()["cases"];
            Assert.That(cases.Count, Is.GreaterThanOrEqualTo(8));
            foreach (var c in cases)
            {
                string name = (string)c["name"];
                var camPosU = V(c["ar_position"]);
                var camFwdU = Vector3.Transform(Vector3.UnitZ, Q(c["ar_rotation_xyzw"]));
                var camPosB = FrameConvert.GToB(V(c["building_position_g"]));
                var camFwdB = FrameConvert.ForwardB(Q(c["building_rotation_xyzw"]));
                var got = Aligner4Dof.Solve(camPosU, camFwdU, camPosB, camFwdB);
                var expected = c["expected"];
                if (expected == null || expected.Type == JTokenType.Null)
                {
                    Assert.That(got, Is.Null, name);
                    continue;
                }
                Assert.That(got, Is.Not.Null, name);
                Assert.That(FrameConvert.YawDiffDeg(got.Value.YawDeg, (float)expected["yaw_deg"]), Is.LessThan(1e-2f), name);
                var t = V(expected["translation"]);
                Assert.That(Vector3.Distance(got.Value.Translation, t), Is.LessThan(1e-3f), name);
            }
        }
    }
}
