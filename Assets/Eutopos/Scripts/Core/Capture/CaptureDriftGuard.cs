using System;
using System.Collections.Generic;
using System.Numerics;

namespace Eutopos.Core.Capture
{
    public sealed class CaptureDriftGuard
    {
        const float PivotDistanceM = 0.05f;
        static readonly float DotAtMinTurn = (float)Math.Cos(CapturePolicy.MinTurnDeg * Math.PI / 360);

        enum Reading { None, Missing, Low, Positive }
        Reading previous;

        public bool HoldAuto { get; private set; }
        public bool Low => previous == Reading.Low;
        public bool Unavailable { get; private set; }

        public void Observe(FeatureWindow window)
        {
            if (window.Frames <= 0)
            {
                // Dua jendela kosong membebaskan Auto tanpa menyatakan fitur sudah pulih.
                if (HoldAuto && previous == Reading.Missing)
                {
                    HoldAuto = false;
                    Unavailable = true;
                }
                previous = Reading.Missing;
                return;
            }

            Unavailable = false;
            var current = FeatureHealth.IsLow(window, 1) ? Reading.Low : Reading.Positive;
            if (current == previous) HoldAuto = current == Reading.Low;
            previous = current;
        }

        public void Reset()
        {
            previous = Reading.None;
            HoldAuto = false;
            Unavailable = false;
        }

        public bool BlocksShot(bool map, bool manual) => map && !manual && HoldAuto;

        public static bool RepeatedPivot(IReadOnlyList<FrameRecord> records, int segment)
        {
            int count = records.Count;
            if (count < 3) return false;
            var a = records[count - 3];
            var b = records[count - 2];
            var c = records[count - 1];
            return a.Segment == segment && b.Segment == segment && c.Segment == segment
                && ShortTurn(a, b) && ShortTurn(b, c);
        }

        static bool ShortTurn(FrameRecord a, FrameRecord b)
        {
            if (Vector3.DistanceSquared(a.Position, b.Position) >= PivotDistanceM * PivotDistanceM)
                return false;
            if (a.Rotation.LengthSquared() == 0 || b.Rotation.LengthSquared() == 0)
                return false;

            float dot = Quaternion.Dot(Quaternion.Normalize(a.Rotation), Quaternion.Normalize(b.Rotation));
            return Math.Abs(dot) <= DotAtMinTurn;
        }
    }
}
