using System.Numerics;

namespace Eutopos.Core.Capture
{
    public sealed class PoseContinuity
    {
        // Ambang diagnostik awal dari rekaman jalan, dapat disetel lewat replay per frame.
        public const float MinJumpM = 0.5f;
        public const float MinJumpSpeedMps = 1.4f;
        const double ResumeTrackingGraceS = 1;
        public int Segment { get; private set; }
        public string Event { get; private set; }
        public float Speed { get; private set; }

        Vector3 previousPosition;
        double previousTime;
        bool hasSample, waitingForConfirmation, checkingResume;
        double? resumeTrackingLostAt;

        public bool Observe(Vector3 position, double now, bool tracking)
        {
            Event = null;
            Speed = 0;
            if (checkingResume && !tracking) resumeTrackingLostAt ??= now;
            bool resumeTimedOut = resumeTrackingLostAt is double lostAt && now - lostAt >= ResumeTrackingGraceS;
            if (!tracking || resumeTimedOut)
            {
                if (checkingResume && !resumeTimedOut) return false;
                if (hasSample)
                {
                    EndSegment();
                    Event = "tracking_lost";
                }
                if (!tracking) return false;
            }

            if (hasSample && now > previousTime)
            {
                float distance = Vector3.Distance(position, previousPosition);
                Speed = distance / (float)(now - previousTime);
                waitingForConfirmation = IsJump(distance, Speed);
                if (waitingForConfirmation)
                {
                    Segment++;
                    Event = "position_jump";
                }
            }

            bool trusted = !waitingForConfirmation;
            checkingResume = false;
            resumeTrackingLostAt = null;
            previousPosition = position;
            previousTime = now;
            hasSample = true;
            return trusted;
        }

        public bool WouldJump(Vector3 position, double now)
        {
            if (!hasSample || now <= previousTime) return false;
            float distance = Vector3.Distance(position, previousPosition);
            return IsJump(distance, distance / (float)(now - previousTime));
        }

        bool IsJump(float distance, float speed) =>
            distance >= MinJumpM && (checkingResume || speed >= MinJumpSpeedMps);

        public void Suspend()
        {
            checkingResume = hasSample;
            resumeTrackingLostAt = null;
        }

        public void EndSegment()
        {
            if (!hasSample) return;
            Segment++;
            waitingForConfirmation = true;
            hasSample = false;
            checkingResume = false;
            resumeTrackingLostAt = null;
        }
    }
}
