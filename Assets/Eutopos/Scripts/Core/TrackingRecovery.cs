namespace Eutopos.Core
{
    public enum RecoveryPhase { None, WaitingForTracking, Realigning }
    public enum TrackingKind { Normal, Limited, Interrupted, WorldOriginReset }

    public readonly struct RecoveryStep
    {
        public readonly RecoveryPhase Phase;
        public readonly bool SceneOutOfPlace;
        public readonly bool ClearAnchor;
        public readonly bool BecameOutOfPlace;
        public readonly bool ShouldRequestRealign;

        public RecoveryStep(
            RecoveryPhase phase,
            bool sceneOutOfPlace,
            bool clearAnchor,
            bool becameOutOfPlace,
            bool shouldRequestRealign)
        {
            Phase = phase;
            SceneOutOfPlace = sceneOutOfPlace;
            ClearAnchor = clearAnchor;
            BecameOutOfPlace = becameOutOfPlace;
            ShouldRequestRealign = shouldRequestRealign;
        }
    }

    /// <summary>
    /// Mesin status pemulihan pelacakan None -> WaitingForTracking -> Realigning dengan masa tenggang 2 detik (R2).
    /// Hanya aktif setelah fix pertama diterima.
    /// </summary>
    public sealed class TrackingRecovery
    {
        public const float DefaultGracePeriodS = 2f;
        public const float DefaultStableTrackingS = 1f;
        public const float DefaultRealignIntervalS = 1.5f;

        public float GracePeriodS = DefaultGracePeriodS;
        public float StableTrackingS = DefaultStableTrackingS;
        public float RealignIntervalS = DefaultRealignIntervalS;

        float limitedSinceT = float.NegativeInfinity;
        float stableSinceT = float.NegativeInfinity;
        float lastAttemptT = float.NegativeInfinity;

        public RecoveryPhase Phase { get; private set; } = RecoveryPhase.None;
        public bool HasFirstFix { get; private set; }
        public bool SceneOutOfPlace => Phase != RecoveryPhase.None;

        public void OnFixAccepted()
        {
            HasFirstFix = true;
            Phase = RecoveryPhase.None;
            limitedSinceT = float.NegativeInfinity;
            stableSinceT = float.NegativeInfinity;
            lastAttemptT = float.NegativeInfinity;
        }

        public void OnAttemptStarted(float now) => lastAttemptT = now;

        public void OnManualReset()
        {
            HasFirstFix = false;
            Phase = RecoveryPhase.None;
            limitedSinceT = float.NegativeInfinity;
            stableSinceT = float.NegativeInfinity;
            lastAttemptT = float.NegativeInfinity;
        }

        public RecoveryStep Update(float now, TrackingKind tracking, bool inFlight, bool halted)
        {
            if (tracking == TrackingKind.WorldOriginReset)
            {
                limitedSinceT = float.NegativeInfinity;
                stableSinceT = float.NegativeInfinity;
                lastAttemptT = float.NegativeInfinity;
                if (!HasFirstFix)
                    return new RecoveryStep(RecoveryPhase.None, false, true, false, false);
                bool became = Phase == RecoveryPhase.None;
                Phase = RecoveryPhase.WaitingForTracking;
                return new RecoveryStep(Phase, true, true, became, false);
            }

            if (!HasFirstFix)
            {
                limitedSinceT = float.NegativeInfinity;
                stableSinceT = float.NegativeInfinity;
                Phase = RecoveryPhase.None;
                return new RecoveryStep(RecoveryPhase.None, false, false, false, false);
            }

            if (Phase == RecoveryPhase.None)
            {
                if (tracking == TrackingKind.Normal)
                {
                    limitedSinceT = float.NegativeInfinity;
                    return new RecoveryStep(RecoveryPhase.None, false, false, false, false);
                }
                if (tracking == TrackingKind.Interrupted)
                {
                    limitedSinceT = float.NegativeInfinity;
                    stableSinceT = float.NegativeInfinity;
                    lastAttemptT = float.NegativeInfinity;
                    Phase = RecoveryPhase.WaitingForTracking;
                    return new RecoveryStep(Phase, true, false, true, false);
                }
                if (float.IsNegativeInfinity(limitedSinceT)) limitedSinceT = now;
                if (now - limitedSinceT >= GracePeriodS)
                {
                    stableSinceT = float.NegativeInfinity;
                    lastAttemptT = float.NegativeInfinity;
                    Phase = RecoveryPhase.WaitingForTracking;
                    return new RecoveryStep(Phase, true, false, true, false);
                }
                return new RecoveryStep(RecoveryPhase.None, false, false, false, false);
            }

            if (Phase == RecoveryPhase.WaitingForTracking)
            {
                if (tracking != TrackingKind.Normal)
                {
                    stableSinceT = float.NegativeInfinity;
                    return new RecoveryStep(Phase, true, false, false, false);
                }
                if (float.IsNegativeInfinity(stableSinceT)) stableSinceT = now;
                if (now - stableSinceT >= StableTrackingS)
                {
                    Phase = RecoveryPhase.Realigning;
                    lastAttemptT = float.NegativeInfinity;
                    return new RecoveryStep(Phase, true, false, false, !inFlight && !halted);
                }
                return new RecoveryStep(Phase, true, false, false, false);
            }

            // Phase == RecoveryPhase.Realigning
            if (tracking != TrackingKind.Normal)
            {
                stableSinceT = float.NegativeInfinity;
                Phase = RecoveryPhase.WaitingForTracking;
                return new RecoveryStep(Phase, true, false, false, false);
            }

            bool shouldRequest = !inFlight && !halted && (now - lastAttemptT >= RealignIntervalS);
            return new RecoveryStep(Phase, true, false, false, shouldRequest);
        }
    }
}
