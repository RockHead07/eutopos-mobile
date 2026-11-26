using System;
using System.Collections.Generic;
using System.Numerics;

namespace Eutopos.Core
{
    public enum CollectorState { Collecting, Ready, GiveUp }

    /// <summary>
    /// Pengumpul frame untuk permintaan /localize-multi (R5 + R6): maks 4 frame berjarak >= 0,4 dtk,
    /// siap saat 4 frame punya rentang arah AR >= 20 derajat; setelah timeout 6 dtk siap jika >= 2 frame, else menyerah.
    /// </summary>
    public sealed class MultiFrameCollector<TFrame>
    {
        public const int DefaultMaxFrames = 4;
        public const int DefaultMinFrames = 2;
        public const float DefaultMinSpacingS = 0.4f;
        public const float DefaultMinViewSpreadDeg = 20f;
        public const float DefaultTimeoutS = 6f;

        public int MaxFrames = DefaultMaxFrames;
        public int MinFrames = DefaultMinFrames;
        public float MinSpacingS = DefaultMinSpacingS;
        public float MinViewSpreadDeg = DefaultMinViewSpreadDeg;
        public float TimeoutS = DefaultTimeoutS;

        readonly List<TFrame> frames = new List<TFrame>();
        readonly List<float?> headings = new List<float?>();
        float lastFrameT = float.NegativeInfinity;

        public CollectorState State { get; private set; } = CollectorState.Collecting;
        public int Count => frames.Count;
        public float SpreadDeg { get; private set; }
        public bool HasDiverseView => SpreadDeg >= MinViewSpreadDeg;
        public float StartedAtS { get; private set; }
        public IReadOnlyList<TFrame> Frames => frames;

        public void Begin(float now)
        {
            frames.Clear();
            headings.Clear();
            StartedAtS = now;
            lastFrameT = float.NegativeInfinity;
            SpreadDeg = 0f;
            State = CollectorState.Collecting;
        }

        public bool CanAcceptAt(float now) =>
            State == CollectorState.Collecting && (frames.Count == 0 || now - lastFrameT >= MinSpacingS - 1e-4f);

        public CollectorState Tick(float now)
        {
            if (State != CollectorState.Collecting) return State;
            if (now - StartedAtS >= TimeoutS)
                State = frames.Count >= MinFrames ? CollectorState.Ready : CollectorState.GiveUp;
            return State;
        }

        public CollectorState TryAdd(float now, TFrame frame, Vector3 camFwdU)
        {
            if (Tick(now) != CollectorState.Collecting) return State;
            if (!CanAcceptAt(now)) return State;

            float? heading = FrameConvert.YawDeg(camFwdU);
            if (frames.Count < MaxFrames)
            {
                frames.Add(frame);
                headings.Add(heading);
            }
            else
            {
                // Sudah punya MaxFrames tetapi rentang sudut pandang masih sempit: ganti satu frame yang
                // paling sedikit mengurangi rentang apabila frame baru memperlebar rentang sudut.
                int bestDrop = -1;
                float bestSpread = SpreadDeg;
                for (int drop = 0; drop < frames.Count; drop++)
                {
                    float candidateSpread = ComputeSpreadReplacing(drop, heading);
                    if (candidateSpread > bestSpread + 1e-3f)
                    {
                        bestSpread = candidateSpread;
                        bestDrop = drop;
                    }
                }
                if (bestDrop >= 0)
                {
                    frames[bestDrop] = frame;
                    headings[bestDrop] = heading;
                }
            }

            lastFrameT = now;
            SpreadDeg = ComputeSpread(headings);
            if (frames.Count >= MaxFrames && SpreadDeg >= MinViewSpreadDeg)
                State = CollectorState.Ready;
            return State;
        }

        float ComputeSpreadReplacing(int replaceIdx, float? newHeading)
        {
            float maxDiff = 0f;
            for (int i = 0; i < headings.Count; i++)
            {
                float? hi = i == replaceIdx ? newHeading : headings[i];
                if (!hi.HasValue) continue;
                for (int j = i + 1; j < headings.Count; j++)
                {
                    float? hj = j == replaceIdx ? newHeading : headings[j];
                    if (!hj.HasValue) continue;
                    float d = FrameConvert.YawDiffDeg(hi.Value, hj.Value);
                    if (d > maxDiff) maxDiff = d;
                }
            }
            return maxDiff;
        }

        static float ComputeSpread(List<float?> list)
        {
            float maxDiff = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].HasValue) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    if (!list[j].HasValue) continue;
                    float d = FrameConvert.YawDiffDeg(list[i].Value, list[j].Value);
                    if (d > maxDiff) maxDiff = d;
                }
            }
            return maxDiff;
        }
    }
}
