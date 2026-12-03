namespace Eutopos.Core
{
    public enum DepthSupport { Unknown, Supported, Unsupported }
    public enum OcclusionState { Checking, Active, Unsupported }

    /// <summary>Tetapkan dukungan sekali per sesi, dengan saklar terpisah untuk uji banding.</summary>
    public sealed class OcclusionPolicy
    {
        public OcclusionState State { get; private set; } = OcclusionState.Checking;
        public bool UserEnabled { get; set; } = true;
        public bool ManagerEnabled => State != OcclusionState.Unsupported && UserEnabled;
        public string Text => !UserEnabled && State != OcclusionState.Unsupported
            ? "dimatikan"
            : StatusText(State);

        public bool Update(DepthSupport support)
        {
            if (State != OcclusionState.Checking) return false;
            if (support == DepthSupport.Supported) State = OcclusionState.Active;
            if (support == DepthSupport.Unsupported) State = OcclusionState.Unsupported;
            return State != OcclusionState.Checking;
        }

        public static string StatusText(OcclusionState state) => state switch
        {
            OcclusionState.Active => "aktif",
            OcclusionState.Unsupported => "tidak didukung",
            _ => "memeriksa",
        };

        // Nilai Supported dari AR Foundation 6.3.4, tanpa referensi Unity di Core.
        public static DepthSupport FromDescriptor(bool hasDescriptor, int supportedValue)
        {
            if (!hasDescriptor) return DepthSupport.Unknown;
            return supportedValue switch
            {
                1 => DepthSupport.Unsupported,
                2 => DepthSupport.Supported,
                _ => DepthSupport.Unknown,
            };
        }
    }

    public static class FrameRate
    {
        public static float Compute(int frames, float seconds) =>
            seconds <= 0f || frames < 0 ? 0f : frames / seconds;
    }
}
