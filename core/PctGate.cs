namespace Hd2Mod
{
    /// <summary>Which of a long run of counted items is worth saying: the first of each phase,
    /// each whole percent, and the last item, which is always said so the line ends exact. A new
    /// phase starts at the percent the old one ended on, so it must speak even at an unchanged
    /// percent (2026-12-07: without this the first matched item of the deploy's second pass was
    /// skipped and the line stalled).</summary>
    public sealed class PctGate
    {
        int pct = -1, phase = int.MinValue;

        public bool Take(double part, int i, int n, int phase)
        {
            if (phase != this.phase) { this.phase = phase; pct = -1; }
            int now = (int)(part * 100);
            if (now == pct && i != n) return false;
            pct = now;
            return true;
        }
    }
}
