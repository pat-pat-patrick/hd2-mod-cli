namespace Hd2Mod
{
    /// <summary>Where the state read's own passes sit inside stage 3 of the window's band:
    /// the conflict pass plans every mod (10..45 %), reads the archives' resource tables
    /// (45..65 %), groups the cards (65..72 %), then reads each mod's details (72..95 %).
    /// Real counts only: done/all is never an invented percent.</summary>
    public static class StageRead
    {
        public static double Share(int step, int done, int all)
        {
            double lo, hi;
            switch (step)
            {
                case 0: lo = 0.10; hi = 0.45; break;
                case 1: lo = 0.45; hi = 0.65; break;
                case 2: lo = 0.65; hi = 0.72; break;
                default: lo = 0.72; hi = 0.95; break;
            }
            double part = all <= 0 ? 0 : done / (double)all;
            return lo + (hi - lo) * (part < 0 ? 0 : part > 1 ? 1 : part);
        }
    }
}
