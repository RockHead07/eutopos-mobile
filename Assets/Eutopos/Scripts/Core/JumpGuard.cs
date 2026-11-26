using System;
using System.Collections.Generic;
using System.Numerics;

namespace Eutopos.Core
{
    public enum CorrectionDecision { Accepted, Confirmed, Candidate, Rejected }
    public enum AnchorTrust { None, Provisional, Corroborated, Trusted }
    public enum GuardViolation { None, Distance, Yaw, Both }

    public readonly struct GuardResult
    {
        public readonly CorrectionDecision Decision;
        public readonly Alignment AppliedAlignment;
        public readonly float JumpM;
        public readonly float YawDiffDeg;
        public readonly GuardViolation Violation;
        public readonly AnchorTrust AnchorTrust;
        public readonly int AnchorSupport;
        public readonly int ChallengerSupport;
        public readonly int RequiredSupport;
        public readonly int ConsecutiveRejections;
        public readonly bool DroppedCandidate;
        public readonly string RejectReason;

        public GuardResult(
            CorrectionDecision decision,
            Alignment appliedAlignment,
            float jumpM,
            float yawDiffDeg,
            GuardViolation violation,
            AnchorTrust anchorTrust,
            int anchorSupport,
            int challengerSupport,
            int requiredSupport,
            int consecutiveRejections,
            bool droppedCandidate,
            string rejectReason = null)
        {
            Decision = decision;
            AppliedAlignment = appliedAlignment;
            JumpM = jumpM;
            YawDiffDeg = yawDiffDeg;
            Violation = violation;
            AnchorTrust = anchorTrust;
            AnchorSupport = anchorSupport;
            ChallengerSupport = challengerSupport;
            RequiredSupport = requiredSupport;
            ConsecutiveRejections = consecutiveRejections;
            DroppedCandidate = droppedCandidate;
            RejectReason = rejectReason;
        }
    }

    /// <summary>
    /// Penjaga anchor 2 sumbu (jarak horizontal dan selisih yaw penyelarasan) tanpa batas waktu (R1).
    /// Fix pertama berstatus provisional; fix yang setuju memperbarui anchor dengan rata-rata tertimbang inlier
    /// (sirkular untuk yaw); fix yang tidak setuju menjadi penantang yang baru menggantikan anchor setelah
    /// cukup dukungan dari sudut pandang yang terpisah.
    /// </summary>
    public sealed class JumpGuard
    {
        public const float DefaultJumpThresholdM = 3f;
        public const float DefaultYawThresholdDeg = 15f;
        public const int DefaultMinChallengerSupports = 2;
        public const float DefaultSeparatedDistM = 1f;
        public const float DefaultSeparatedYawDeg = 30f;
        public const float DefaultPriorRadiusM = 20f;
        /// <summary>Pengali bobot koreksi lama tiap ada koreksi baru di klaster yang sama (0,5 = paruh per koreksi).</summary>
        const double RecencyDecay = 0.5;

        public float JumpThresholdM = DefaultJumpThresholdM;
        public float YawThresholdDeg = DefaultYawThresholdDeg;
        public int MinChallengerSupports = DefaultMinChallengerSupports;
        public float SeparatedDistM = DefaultSeparatedDistM;
        public float SeparatedYawDeg = DefaultSeparatedYawDeg;

        readonly List<Cluster> challengers = new List<Cluster>();
        Cluster anchor;
        int consecutiveRejections;

        public bool HasCandidate => challengers.Count > 0;
        public bool HasAnchor => anchor != null;
        public AnchorTrust Trust => anchor == null ? AnchorTrust.None : anchor.Trust;
        public int AnchorSupport => anchor == null ? 0 : anchor.Support;

        public void Reset()
        {
            anchor = null;
            challengers.Clear();
            consecutiveRejections = 0;
        }

        public GuardResult Evaluate(
            float t,
            Alignment? current,
            Alignment proposed,
            Vector3 camPosU,
            float camYawU = 0f,
            int inliers = 100,
            bool ambiguous = false,
            bool outsidePrior = false)
        {
            string lowConfidenceReason = LowConfidenceReason(ambiguous, outsidePrior);
            if (current == null || anchor == null)
            {
                if (lowConfidenceReason != null)
                {
                    consecutiveRejections++;
                    return new GuardResult(
                        CorrectionDecision.Rejected,
                        default,
                        0f,
                        0f,
                        GuardViolation.None,
                        Trust,
                        AnchorSupport,
                        0,
                        MinChallengerSupports,
                        consecutiveRejections,
                        false,
                        lowConfidenceReason);
                }
                anchor = new Cluster(proposed, camPosU, camYawU, inliers);
                challengers.Clear();
                consecutiveRejections = 0;
                return new GuardResult(
                    CorrectionDecision.Accepted,
                    anchor.Alignment,
                    0f,
                    0f,
                    GuardViolation.None,
                    anchor.Trust,
                    anchor.Support,
                    0,
                    RequiredFor(anchor.Support),
                    0,
                    false);
            }

            Alignment reference = anchor.Alignment;
            Vector3 measuredB = proposed.UToB(camPosU);
            float jump = Horizontal(reference.UToB(camPosU), measuredB);
            float yawDiff = FrameConvert.YawDiffDeg(reference.YawDeg, proposed.YawDeg);
            bool badDist = jump > JumpThresholdM;
            bool badYaw = yawDiff > YawThresholdDeg;

            if (!badDist && !badYaw)
            {
                bool dropped = challengers.Count > 0;
                challengers.Clear();
                consecutiveRejections = 0;
                anchor.Add(proposed, camPosU, camYawU, inliers, SeparatedDistM, SeparatedYawDeg);
                return new GuardResult(
                    CorrectionDecision.Accepted,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    GuardViolation.None,
                    anchor.Trust,
                    anchor.Support,
                    0,
                    RequiredFor(anchor.Support),
                    0,
                    dropped);
            }

            GuardViolation violation = badDist && badYaw
                ? GuardViolation.Both
                : (badDist ? GuardViolation.Distance : GuardViolation.Yaw);

            if (lowConfidenceReason != null)
            {
                consecutiveRejections++;
                return new GuardResult(
                    CorrectionDecision.Rejected,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    violation,
                    anchor.Trust,
                    anchor.Support,
                    0,
                    RequiredFor(anchor.Support),
                    consecutiveRejections,
                    false,
                    lowConfidenceReason);
            }

            Cluster matched = FindMatchingChallenger(proposed, camPosU, measuredB);
            if (matched == null)
            {
                matched = new Cluster(proposed, camPosU, camYawU, inliers);
                challengers.Add(matched);
            }
            else
            {
                matched.Add(proposed, camPosU, camYawU, inliers, SeparatedDistM, SeparatedYawDeg);
            }

            int required = RequiredFor(anchor.Support);
            if (matched.Support >= required)
            {
                anchor = matched;
                challengers.Clear();
                consecutiveRejections = 0;
                return new GuardResult(
                    CorrectionDecision.Confirmed,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    violation,
                    anchor.Trust,
                    anchor.Support,
                    anchor.Support,
                    required,
                    0,
                    false);
            }

            consecutiveRejections++;
            return new GuardResult(
                CorrectionDecision.Candidate,
                anchor.Alignment,
                jump,
                yawDiff,
                violation,
                anchor.Trust,
                anchor.Support,
                matched.Support,
                required,
                consecutiveRejections,
                false);
        }

        static string LowConfidenceReason(bool ambiguous, bool outsidePrior)
        {
            if (ambiguous && outsidePrior) return "ambiguous_and_outside_prior";
            if (ambiguous) return "ambiguous";
            if (outsidePrior) return "outside_prior";
            return null;
        }

        int RequiredFor(int anchorSupport) => Math.Max(MinChallengerSupports, anchorSupport + 1);

        public GuardResult EvaluateMulti(
            float t,
            Alignment? current,
            Alignment consensus,
            Vector3 camPosU,
            float camYawU,
            int inliers,
            int framesAgreeing,
            bool viewDiverse)
        {
            if (!viewDiverse || framesAgreeing < 2)
                return Evaluate(t, current, consensus, camPosU, camYawU, inliers);

            if (current == null || anchor == null)
            {
                anchor = new Cluster(consensus, camPosU, camYawU, inliers, framesAgreeing, forceTrusted: true);
                challengers.Clear();
                consecutiveRejections = 0;
                return new GuardResult(
                    CorrectionDecision.Accepted,
                    anchor.Alignment,
                    0f,
                    0f,
                    GuardViolation.None,
                    anchor.Trust,
                    anchor.Support,
                    0,
                    RequiredFor(anchor.Support),
                    0,
                    false);
            }

            Alignment reference = anchor.Alignment;
            Vector3 measuredB = consensus.UToB(camPosU);
            float jump = Horizontal(reference.UToB(camPosU), measuredB);
            float yawDiff = FrameConvert.YawDiffDeg(reference.YawDeg, consensus.YawDeg);
            bool badDist = jump > JumpThresholdM;
            bool badYaw = yawDiff > YawThresholdDeg;
            bool agrees = !badDist && !badYaw;
            GuardViolation violation = agrees
                ? GuardViolation.None
                : (badDist && badYaw ? GuardViolation.Both : (badDist ? GuardViolation.Distance : GuardViolation.Yaw));

            if (anchor.Trust != AnchorTrust.Trusted)
            {
                bool dropped = challengers.Count > 0;
                anchor = new Cluster(consensus, camPosU, camYawU, inliers, framesAgreeing, forceTrusted: true);
                challengers.Clear();
                consecutiveRejections = 0;
                return new GuardResult(
                    agrees ? CorrectionDecision.Accepted : CorrectionDecision.Confirmed,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    violation,
                    anchor.Trust,
                    anchor.Support,
                    agrees ? 0 : anchor.Support,
                    RequiredFor(anchor.Support),
                    0,
                    dropped);
            }

            if (agrees)
            {
                bool dropped = challengers.Count > 0;
                challengers.Clear();
                consecutiveRejections = 0;
                anchor.Add(consensus, camPosU, camYawU, inliers, SeparatedDistM, SeparatedYawDeg);
                return new GuardResult(
                    CorrectionDecision.Accepted,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    GuardViolation.None,
                    anchor.Trust,
                    anchor.Support,
                    0,
                    RequiredFor(anchor.Support),
                    0,
                    dropped);
            }

            Cluster matched = FindMatchingChallenger(consensus, camPosU, measuredB);
            if (matched == null)
            {
                matched = new Cluster(consensus, camPosU, camYawU, inliers, framesAgreeing, forceTrusted: true);
                challengers.Add(matched);
            }
            else
            {
                matched.AddMulti(consensus, camPosU, camYawU, inliers, framesAgreeing, SeparatedDistM, SeparatedYawDeg);
            }

            int required = RequiredFor(anchor.Support);
            if (matched.Support >= required)
            {
                anchor = matched;
                challengers.Clear();
                consecutiveRejections = 0;
                return new GuardResult(
                    CorrectionDecision.Confirmed,
                    anchor.Alignment,
                    jump,
                    yawDiff,
                    violation,
                    anchor.Trust,
                    anchor.Support,
                    anchor.Support,
                    required,
                    0,
                    false);
            }

            consecutiveRejections++;
            return new GuardResult(
                CorrectionDecision.Candidate,
                anchor.Alignment,
                jump,
                yawDiff,
                violation,
                anchor.Trust,
                anchor.Support,
                matched.Support,
                required,
                consecutiveRejections,
                false);
        }

        public bool TryComputePrior(
            Alignment? current, Vector3 camPosU, out float priorX, out float priorY, out float radiusM)
        {
            if (!HasAnchor || (Trust != AnchorTrust.Corroborated && Trust != AnchorTrust.Trusted))
            {
                priorX = 0f;
                priorY = 0f;
                radiusM = 0f;
                return false;
            }
            Alignment align = current ?? anchor.Alignment;
            Vector3 posG = FrameConvert.BToG(align.UToB(camPosU));
            priorX = posG.X;
            priorY = posG.Y;
            radiusM = DefaultPriorRadiusM;
            return true;
        }

        Cluster FindMatchingChallenger(Alignment proposed, Vector3 camPosU, Vector3 measuredB)
        {
            for (int i = 0; i < challengers.Count; i++)
            {
                var c = challengers[i];
                float d = Horizontal(c.Alignment.UToB(camPosU), measuredB);
                float y = FrameConvert.YawDiffDeg(c.Alignment.YawDeg, proposed.YawDeg);
                if (d <= JumpThresholdM && y <= YawThresholdDeg) return c;
            }
            return null;
        }

        static float Horizontal(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return MathF.Sqrt(dx * dx + dz * dz);
        }

        readonly struct Viewpoint
        {
            public readonly Vector3 CamPosU;
            public readonly float CamYawU;

            public Viewpoint(Vector3 camPosU, float camYawU)
            {
                CamPosU = camPosU;
                CamYawU = camYawU;
            }
        }

        sealed class Cluster
        {
            readonly List<Viewpoint> viewpoints = new List<Viewpoint>();
            int extraSupport;
            bool forceTrusted;
            double weightSum, txSum, tySum, tzSum, sinSum, cosSum;

            public Alignment Alignment { get; private set; }
            public int Support => viewpoints.Count + extraSupport;
            public AnchorTrust Trust => (forceTrusted || Support >= 3)
                ? AnchorTrust.Trusted
                : (Support == 2 ? AnchorTrust.Corroborated : AnchorTrust.Provisional);

            public Cluster(
                Alignment first,
                Vector3 camPosU,
                float camYawU,
                int inliers,
                int supportCount = 1,
                bool forceTrusted = false)
            {
                Accumulate(first, inliers);
                viewpoints.Add(new Viewpoint(camPosU, camYawU));
                extraSupport = Math.Max(0, supportCount - 1);
                this.forceTrusted = forceTrusted;
            }

            public void Add(
                Alignment fix, Vector3 camPosU, float camYawU, int inliers, float minDistM, float minYawDeg)
            {
                Accumulate(fix, inliers);
                if (IsSeparatedFromAll(camPosU, camYawU, minDistM, minYawDeg))
                    viewpoints.Add(new Viewpoint(camPosU, camYawU));
            }

            public void AddMulti(
                Alignment fix,
                Vector3 camPosU,
                float camYawU,
                int inliers,
                int framesAgreeing,
                float minDistM,
                float minYawDeg)
            {
                Accumulate(fix, inliers);
                forceTrusted = true;
                int gain = Math.Max(1, framesAgreeing);
                if (IsSeparatedFromAll(camPosU, camYawU, minDistM, minYawDeg))
                {
                    viewpoints.Add(new Viewpoint(camPosU, camYawU));
                    extraSupport += gain - 1;
                }
                else
                {
                    extraSupport += gain;
                }
            }

            void Accumulate(Alignment fix, int inliers)
            {
                // Bobot koreksi lama meluruh supaya anchor tetap mengikuti drift ARCore yang menumpuk sambil
                // berjalan; rata-rata seluruh sesi akan membuat koreksi berkala nyaris tidak berpengaruh.
                weightSum *= RecencyDecay; txSum *= RecencyDecay; tySum *= RecencyDecay; tzSum *= RecencyDecay;
                sinSum *= RecencyDecay; cosSum *= RecencyDecay;
                double w = Math.Max(1, inliers);
                double rad = fix.YawDeg * Math.PI / 180.0;
                weightSum += w;
                txSum += w * fix.Translation.X;
                tySum += w * fix.Translation.Y;
                tzSum += w * fix.Translation.Z;
                sinSum += w * Math.Sin(rad);
                cosSum += w * Math.Cos(rad);
                float meanYaw = (float)(Math.Atan2(sinSum, cosSum) * 180.0 / Math.PI);
                var meanT = new Vector3(
                    (float)(txSum / weightSum),
                    (float)(tySum / weightSum),
                    (float)(tzSum / weightSum));
                Alignment = new Alignment(meanYaw, meanT);
            }

            bool IsSeparatedFromAll(Vector3 camPosU, float camYawU, float minDistM, float minYawDeg)
            {
                for (int i = 0; i < viewpoints.Count; i++)
                {
                    var v = viewpoints[i];
                    if (Horizontal(v.CamPosU, camPosU) < minDistM &&
                        FrameConvert.YawDiffDeg(v.CamYawU, camYawU) < minYawDeg)
                        return false;
                }
                return true;
            }
        }
    }
}
