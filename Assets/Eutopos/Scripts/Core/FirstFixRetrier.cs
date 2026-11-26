using System;

namespace Eutopos.Core
{
    public readonly struct RetryOutcome
    {
        public readonly bool Silent;
        public readonly bool Stop;
        public readonly float NextDelayS;

        public RetryOutcome(bool silent, bool stop, float nextDelayS)
        {
            Silent = silent;
            Stop = stop;
            NextDelayS = nextDelayS;
        }
    }

    /// <summary>
    /// Penjadwal fix pertama otomatis dengan retry senyap dan backoff (R3).
    /// "Tidak ketemu" mengulang setelah ~1 dtk maks 5 kali; jaringan/5xx backoff 2, 4, 8 dtk;
    /// 401/403/503 (StopsTimer) langsung berhenti dan melapor.
    /// </summary>
    public sealed class FirstFixRetrier
    {
        public const float DefaultNotFoundDelayS = 1f;
        public const int DefaultMaxNotFoundRetries = 5;
        public static readonly float[] DefaultErrorBackoffsS = { 2f, 4f, 8f };

        public float NotFoundDelayS = DefaultNotFoundDelayS;
        public int MaxNotFoundRetries = DefaultMaxNotFoundRetries;
        public float[] ErrorBackoffsS = (float[])DefaultErrorBackoffsS.Clone();

        float nextAllowedT = float.NegativeInfinity;

        public bool Completed { get; private set; }
        public bool Exhausted { get; private set; }
        public int NotFoundCount { get; private set; }
        public int ErrorCount { get; private set; }

        public bool ShouldStart(float now, bool tracking, bool configReady, bool inFlight, bool halted) =>
            !Completed && !Exhausted && tracking && configReady && !inFlight && !halted && now >= nextAllowedT;

        public void OnStarted() { }

        public void OnFixAccepted()
        {
            Completed = true;
            Exhausted = false;
            NotFoundCount = 0;
            ErrorCount = 0;
            nextAllowedT = float.NegativeInfinity;
        }

        public void Reset()
        {
            Completed = false;
            Exhausted = false;
            NotFoundCount = 0;
            ErrorCount = 0;
            nextAllowedT = float.NegativeInfinity;
        }

        public RetryOutcome OnResult(float now, VpsStatus status)
        {
            if (Completed) return new RetryOutcome(false, true, 0f);

            if (VpsResponses.StopsTimer(status) || status == VpsStatus.NotAligned)
            {
                Exhausted = true;
                return new RetryOutcome(false, true, 0f);
            }

            if (status == VpsStatus.Failed || status == VpsStatus.NotFound)
            {
                ErrorCount = 0;
                NotFoundCount++;
                if (NotFoundCount > MaxNotFoundRetries)
                {
                    Exhausted = true;
                    return new RetryOutcome(false, true, 0f);
                }
                nextAllowedT = now + NotFoundDelayS;
                return new RetryOutcome(true, false, NotFoundDelayS);
            }

            // NetworkError / ServerError / timeout: backoff 2, 4, 8 dtk lalu bertahan di 8 dtk
            int idx = ErrorBackoffsS.Length == 0 ? 0 : Math.Min(ErrorCount, ErrorBackoffsS.Length - 1);
            float delay = ErrorBackoffsS.Length == 0 ? 8f : ErrorBackoffsS[idx];
            ErrorCount++;
            nextAllowedT = now + delay;
            bool silent = ErrorCount <= ErrorBackoffsS.Length;
            return new RetryOutcome(silent, false, delay);
        }
    }
}
