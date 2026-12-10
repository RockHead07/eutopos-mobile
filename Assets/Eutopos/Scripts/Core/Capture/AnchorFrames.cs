using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    // Matematika pose lokal dan perpindahan anchor tanpa ketergantungan UnityEngine.
    public static class AnchorFrames
    {
        public static string ChooseAnchor(Vector3 photoPosition, IReadOnlyList<(string Id, Vector3 Position)> anchors, float radiusM)
        {
            if (anchors == null || anchors.Count == 0 || float.IsNaN(radiusM) || radiusM < 0f)
                return null;

            float maxSq = float.IsPositiveInfinity(radiusM) ? float.PositiveInfinity : radiusM * radiusM;
            string bestId = null;
            float bestSq = float.PositiveInfinity;

            for (int i = 0; i < anchors.Count; i++)
            {
                var item = anchors[i];
                if (string.IsNullOrEmpty(item.Id)) continue;
                float distSq = Vector3.DistanceSquared(photoPosition, item.Position);
                if (distSq <= maxSq && distSq < bestSq)
                {
                    bestSq = distSq;
                    bestId = item.Id;
                }
            }

            return bestId;
        }

        public static (Vector3 Position, Quaternion Rotation) ToLocal(
            (Vector3 Position, Quaternion Rotation) anchor,
            (Vector3 Position, Quaternion Rotation) photo)
        {
            Quaternion anchorRot = NormalizeOrIdentity(anchor.Rotation);
            Quaternion photoRot = NormalizeOrIdentity(photo.Rotation);
            Quaternion invAnchor = Quaternion.Inverse(anchorRot);
            Vector3 localPos = Vector3.Transform(photo.Position - anchor.Position, invAnchor);
            Quaternion localRot = NormalizeOrIdentity(invAnchor * photoRot);
            return (localPos, localRot);
        }

        public static (Vector3 Position, Quaternion Rotation) Resolve(
            (Vector3 Position, Quaternion Rotation) anchorNow,
            (Vector3 Position, Quaternion Rotation) local)
        {
            Quaternion anchorRot = NormalizeOrIdentity(anchorNow.Rotation);
            Quaternion localRot = NormalizeOrIdentity(local.Rotation);
            Vector3 worldPos = anchorNow.Position + Vector3.Transform(local.Position, anchorRot);
            Quaternion worldRot = NormalizeOrIdentity(anchorRot * localRot);
            return (worldPos, worldRot);
        }

        public static (float Meters, float Degrees) Displacement(
            (Vector3 Position, Quaternion Rotation) created,
            (Vector3 Position, Quaternion Rotation) now)
        {
            float meters = Vector3.Distance(created.Position, now.Position);
            Quaternion q0 = NormalizeOrIdentity(created.Rotation);
            Quaternion q1 = NormalizeOrIdentity(now.Rotation);
            double dot = Math.Abs((double)Quaternion.Dot(q0, q1));
            if (dot > 1.0) dot = 1.0;
            float degrees = (float)(2.0 * Math.Acos(dot) * (180.0 / Math.PI));
            return (meters, degrees);
        }

        public static float YawDifferenceDeg(Quaternion before, Quaternion after)
        {
            Vector3 f0 = Vector3.Transform(Vector3.UnitZ, NormalizeOrIdentity(before));
            Vector3 f1 = Vector3.Transform(Vector3.UnitZ, NormalizeOrIdentity(after));
            float h0Sq = f0.X * f0.X + f0.Z * f0.Z;
            float h1Sq = f1.X * f1.X + f1.Z * f1.Z;
            if (h0Sq < 1e-6f || h1Sq < 1e-6f)
                return Displacement((Vector3.Zero, before), (Vector3.Zero, after)).Degrees;

            double a0 = Math.Atan2(f0.X, f0.Z);
            double a1 = Math.Atan2(f1.X, f1.Z);
            double deg = Math.Abs(a1 - a0) * (180.0 / Math.PI) % 360.0;
            if (deg > 180.0) deg = 360.0 - deg;
            return (float)deg;
        }

        public static string AnchoredLine(
            FrameRecord record,
            Vector3 resolvedPosition,
            Quaternion resolvedRotation,
            string anchorId)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var k = record.K;
            var rawP = record.Position;
            var rawQ = record.Rotation;
            return new JObject
            {
                ["file"] = record.File,
                ["t_ns"] = record.TimestampNs,
                ["position"] = new JArray(resolvedPosition.X, resolvedPosition.Y, resolvedPosition.Z),
                ["rotation_xyzw"] = new JArray(resolvedRotation.X, resolvedRotation.Y, resolvedRotation.Z, resolvedRotation.W),
                ["tracking"] = record.Tracking,
                ["K"] = new JObject
                {
                    ["fx"] = k.Fx, ["fy"] = k.Fy, ["cx"] = k.Cx, ["cy"] = k.Cy,
                    ["width"] = k.Width, ["height"] = k.Height,
                },
                ["segment"] = record.Segment,
                ["position_raw"] = new JArray(rawP.X, rawP.Y, rawP.Z),
                ["rotation_raw"] = new JArray(rawQ.X, rawQ.Y, rawQ.Z, rawQ.W),
                ["anchor_id"] = anchorId != null ? (JToken)anchorId : JValue.CreateNull(),
            }.ToString(Formatting.None);
        }

        static Quaternion NormalizeOrIdentity(Quaternion q)
        {
            float lenSq = q.LengthSquared();
            if (lenSq <= 1e-12f || float.IsNaN(lenSq) || float.IsInfinity(lenSq))
                return Quaternion.Identity;
            return Quaternion.Normalize(q);
        }
    }
}
