namespace Hd2Mod
{
    /// <summary>The manager's Deploy button and its footer line: one decision, used by the
    /// render and by every command, so a command cannot light a button the state would not.
    /// <para>waiting is a quick change (a switch, an option, the order) still on its way; the
    /// state on show is older than the library until the read after it has been drawn.</para></summary>
    public static class DeployGate
    {
        public static bool Enabled(bool busy, int waiting, bool fromSaved, bool deploying, bool stateCurrent,
                                   bool onOfficial, bool targetOffered, bool targetFound, bool targetRunning)
            => !busy && waiting == 0 && !fromSaved && stateCurrent && !deploying
               && (onOfficial || (targetOffered && targetFound && !targetRunning));

        /// <summary>How long a "Done: ..." line holds the footer once it no longer hides work to
        /// deploy. Three seconds is long enough to read, short enough not to look like the state.</summary>
        public const double DoneSeconds = 3;

        public static bool ShowDone(int pending, double doneAgeSeconds)
            => pending == 0 && doneAgeSeconds < DoneSeconds;
    }
}
