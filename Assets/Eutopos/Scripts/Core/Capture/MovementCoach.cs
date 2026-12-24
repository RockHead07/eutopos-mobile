using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public sealed class MovementCoach
    {
        public const double DefaultWindowS = 5;
        const float StepM = 0.30f;
        const double TurnDeg = 10;
        const double SampleS = 0.1;
        readonly double windowS;
        readonly Queue<(double time, Vector3 position, double angle)> samples = new();
        (double time, Vector3 position, double angle)? left;
        int lastSegment;
        Quaternion lastRotation;
        double lastTime, totalAngle;
        Vector3 promptOrigin;

        public string Condition { get; private set; }
        public string Message => Condition switch
        {
            "A" => "Take a step sideways. Turning in place loses tracking.",
            "B" => "Move to capture more points.",
            _ => null,
        };
        public float DistanceM { get; private set; }
        public double RotationDeg { get; private set; }

        public MovementCoach(double windowS = DefaultWindowS)
        {
            this.windowS = windowS;
        }

        public void MarkShown(Vector3 position) => promptOrigin = position;

        public void Reset()
        {
            samples.Clear();
            left = null;
            Condition = null;
            DistanceM = 0;
            totalAngle = RotationDeg = 0;
        }

        public void Observe(Vector3 position, Quaternion rotation, double now, bool tracking, int segment)
        {
            if (!tracking || segment != lastSegment || now < lastTime) Reset();
            if (!tracking) return;
            lastSegment = segment;
            if (samples.Count > 0)
            {
                if (now - lastTime < SampleS - 1e-6) return;
                // Sudut terpendek tiap sampel tetap dijumlahkan saat arah putar berbalik.
                var delta = Quaternion.Conjugate(lastRotation) * rotation;
                double sin = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y + delta.Z * delta.Z);
                totalAngle += 360 / Math.PI * Math.Atan2(sin, Math.Abs(delta.W));
            }
            lastRotation = rotation;
            lastTime = now;
            samples.Enqueue((now, position, totalAngle));

            // Interpolasi batas kiri supaya jendela tetap lima detik meski frame tidak seragam.
            double start = now - windowS;
            while (samples.Count > 1 && samples.Peek().time <= start) left = samples.Dequeue();
            if (!left.HasValue) return;
            var a = left.Value;
            var b = samples.Peek();
            double fraction = (start - a.time) / (b.time - a.time);
            var origin = Vector3.Lerp(a.position, b.position, (float)fraction);
            DistanceM = Vector3.Distance(position, origin);
            RotationDeg = totalAngle - (a.angle + fraction * (b.angle - a.angle));

            if (Condition != null && Vector3.Distance(position, promptOrigin) >= StepM)
            {
                Condition = null;
                return;
            }
            // B boleh naik menjadi A saat mulai berputar. Jangan kembali ke B sebelum bergeser.
            if (DistanceM >= StepM || Condition == "A") return;
            string next = Math.Round(RotationDeg, 5) > TurnDeg ? "A" : "B";
            if (next == Condition) return;
            promptOrigin = position;
            Condition = next;
        }

        public string DiagnosticLine(double seconds, string condition, bool visible, int? points) =>
            new JObject
            {
                ["event"] = "movement_prompt", ["t_s"] = seconds,
                ["condition"] = condition, ["visible"] = visible,
                ["distance_m"] = DistanceM, ["rotation_deg"] = RotationDeg,
                ["points_p50"] = points,
            }.ToString(Formatting.None);
    }
}
