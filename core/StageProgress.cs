namespace Hd2Mod
{
    /// <summary>Where a piece of work of known length stands, for a footer that has no
    /// real share to show: the stage in hand, how many of the whole are done, and that
    /// as a share. <para>A stage names what is being done, so while the piece is active
    /// the stage in hand is the one after the finished ones; the share counts only
    /// finished stages, so it never runs ahead of what is really done.</para></summary>
    public sealed class StageProgress
    {
        bool active;
        int done;

        /// <summary>True from <see cref="Begin"/> until <see cref="End"/>.</summary>
        public bool Active => active;

        /// <summary>How many stages the whole has; zero when no piece is active.</summary>
        public int Total { get; private set; }

        /// <summary>Finished stages, never past <see cref="Total"/>.</summary>
        public int Done => done;

        /// <summary>The stage in hand: the one after the finished ones, never past the
        /// total; zero when no piece is active.</summary>
        public int Current => active ? System.Math.Min(Total, done + 1) : 0;

        /// <summary>Finished of the whole as a share in 0..1; zero for a whole of no stages.</summary>
        public double Share => Total <= 0 ? 0 : System.Math.Min(1, done / (double)Total);

        /// <summary>Starts a piece of the given number of stages, none finished yet.</summary>
        public void Begin(int total)
        {
            active = true;
            Total = total;
            done = 0;
        }

        /// <summary>Marks one stage finished, a stage past the total still the total.</summary>
        public void Complete()
        {
            if (done < Total) done++;
        }

        /// <summary>Clears the piece: no stage in hand and no share.</summary>
        public void End()
        {
            active = false;
            Total = 0;
            done = 0;
        }
    }
}
