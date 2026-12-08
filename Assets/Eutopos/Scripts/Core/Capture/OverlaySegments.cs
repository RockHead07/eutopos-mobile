using System.Collections.Generic;

namespace Eutopos.Core.Capture
{
    public sealed class OverlaySegments
    {
        readonly HashSet<int> shown = new HashSet<int>();
        int epoch;
        public int Current { get; private set; }

        public void Start(int segment, int frameEpoch)
        {
            shown.Clear();
            shown.Add(segment);
            Current = segment;
            epoch = frameEpoch;
        }

        public bool Observe(int segment, int frameEpoch)
        {
            if (frameEpoch == epoch)
            {
                shown.Add(segment);
                Current = segment;
                return false;
            }

            bool dropped = shown.Count > (shown.Contains(segment) ? 1 : 0);
            Start(segment, frameEpoch);
            return dropped;
        }

        public bool Shows(int segment) => shown.Contains(segment);
    }
}
