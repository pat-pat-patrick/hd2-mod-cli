using System;

namespace Hd2Mod
{
    /// <summary>Where a piece of work of known length stands, for a footer that has no real
    /// share to show: the stage in hand, how many of the whole are done, and that as a share.
    /// <para>A stage names what is being done, so while the piece is active the stage in hand is
    /// the one after the finished ones; the share counts only finished stages, so it never runs
    /// ahead of what is really done.</para>
    /// <para>Stages need not be equal: a long step (the deploy's own file writes) takes a larger
    /// part of the bar than a short one. <see cref="Begin(int[])"/> takes one weight per stage;
    /// the share is the finished weights over the whole, so the footer's count and the bar agree
    /// in intent while the bar moves in proportion to the real length.</para></summary>
    public sealed class StageProgress
    {
        bool active;
        int done;
        int[] weights = new int[0];

        /// <summary>True from <see cref="Begin"/> until <see cref="End"/>.</summary>
        public bool Active => active;

        /// <summary>How many stages the whole has; zero when no piece is active.</summary>
        public int Total { get; private set; }

        /// <summary>Finished stages, never past <see cref="Total"/>.</summary>
        public int Done => done;

        /// <summary>The stage in hand: the one after the finished ones, never past the
        /// total; zero when no piece is active.</summary>
        public int Current => active ? Math.Min(Total, done + 1) : 0;

        /// <summary>Finished of the whole as a share in 0..1, by the stages' weights; zero for a
        /// whole of no stages.</summary>
        public double Share
        {
            get
            {
                if (Total <= 0) return 0;
                int all = 0, reached = 0;
                for (int i = 0; i < Total; i++)
                {
                    all += weights[i];
                    if (i < done) reached += weights[i];
                }
                return all <= 0 ? 0 : Math.Min(1, reached / (double)all);
            }
        }

        /// <summary>The share of the whole one stage takes, by index (0-based); zero when the
        /// index is outside the piece. The stage in hand's own progress is multiplied by it.</summary>
        public double WeightShare(int index)
        {
            if (Total <= 0 || index < 0 || index >= Total) return 0;
            int all = 0;
            for (int i = 0; i < Total; i++) all += weights[i];
            return all <= 0 ? 0 : weights[index] / (double)all;
        }

        /// <summary>Starts a piece of the given number of stages, none finished yet, each of the
        /// same length.</summary>
        public void Begin(int total) => Begin(Equal(total));

        /// <summary>Starts a piece whose stages have the given weights (their relative lengths);
        /// a weight of zero or less counts as one.</summary>
        public void Begin(int[] stageWeights)
        {
            active = true;
            weights = new int[stageWeights?.Length ?? 0];
            for (int i = 0; i < weights.Length; i++) weights[i] = stageWeights[i] > 0 ? stageWeights[i] : 1;
            Total = weights.Length;
            done = 0;
        }

        static int[] Equal(int total)
        {
            var w = new int[Math.Max(0, total)];
            for (int i = 0; i < w.Length; i++) w[i] = 1;
            return w;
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
            weights = new int[0];
        }
    }
}
