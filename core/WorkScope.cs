namespace Hd2Mod
{
    /// <summary>One user operation as one span of active work: its short steps (an
    /// optimistic change, a command, a state read, a render) accumulate instead of
    /// being measured one at a time, so several steps under 300ms still add up.
    /// <para>The GUI supplies the milliseconds; no wall clock lives in core.</para></summary>
    public sealed class WorkScope
    {
        bool active;
        long started;
        long last;
        long elapsed;

        /// <summary>True from the first note until a <see cref="Tick"/> times the
        /// scope out after an idle gap.</summary>
        public bool Active => active;

        /// <summary>Starts a scope on the first note; later notes keep that scope and
        /// only refresh its last-seen time.</summary>
        public void Note(long nowMs)
        {
            if (!active)
            {
                active = true;
                started = nowMs;
                last = nowMs;
                elapsed = 0;
            }
            else last = nowMs;
        }

        /// <summary>Work so far: completed spans plus this span up to its last note.
        /// Time since the last note is idle, so it is not counted; after the scope
        /// ends the frozen total is returned.</summary>
        public long ElapsedMs(long nowMs)
            => active ? elapsed + (last - started) : elapsed;

        /// <summary>Ends the scope once no note has arrived for gapMs, freezing the
        /// elapsed total. Inside the gap it leaves the scope alone.</summary>
        public void Tick(long nowMs, long gapMs)
        {
            if (active && nowMs - last >= gapMs)
            {
                elapsed += last - started;
                active = false;
            }
        }

        /// <summary>Clears the scope and its accumulated time.</summary>
        public void Reset()
        {
            active = false;
            started = 0;
            last = 0;
            elapsed = 0;
        }
    }
}
