using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>The manager's Deploy button and its footer line: one rule, used by the
    /// render and by every command, so a command cannot light a button the state would not.</summary>
    public class DeployGateTests
    {
        [Fact]
        public void Deploy_is_disabled_while_a_command_runs()
        {
            Assert.False(DeployGate.Enabled(busy: true, waiting: 0, fromSaved: false, deploying: false,
                stateCurrent: true, onOfficial: true, targetOffered: true, targetFound: true, targetRunning: false));
        }

        [Fact]
        public void Deploy_is_disabled_while_a_quick_change_is_still_on_its_way()
        {
            Assert.False(DeployGate.Enabled(busy: false, waiting: 1, fromSaved: false, deploying: false,
                stateCurrent: true, onOfficial: true, targetOffered: true, targetFound: true, targetRunning: false));
        }

        [Fact]
        public void Deploy_is_disabled_until_a_state_read_replaces_a_saved_list()
        {
            Assert.False(DeployGate.Enabled(busy: false, waiting: 0, fromSaved: true, deploying: false,
                stateCurrent: true, onOfficial: true, targetOffered: true, targetFound: true, targetRunning: false));
        }

        [Fact]
        public void Deploy_is_disabled_while_the_shown_state_is_older_than_the_library()
        {
            Assert.False(DeployGate.Enabled(busy: false, waiting: 0, fromSaved: false, deploying: false,
                stateCurrent: false, onOfficial: true, targetOffered: true, targetFound: true, targetRunning: false));
        }

        [Fact]
        public void Deploy_is_enabled_when_the_state_is_current_and_a_deploy_is_allowed()
        {
            Assert.True(DeployGate.Enabled(busy: false, waiting: 0, fromSaved: false, deploying: false,
                stateCurrent: true, onOfficial: true, targetOffered: true, targetFound: true, targetRunning: false));
        }

        [Fact]
        public void A_done_line_never_hides_work_waiting_to_be_deployed()
        {
            Assert.False(DeployGate.ShowDone(pending: 2, doneAgeSeconds: 0.5));
        }

        [Fact]
        public void A_done_line_expires_after_three_seconds()
        {
            Assert.False(DeployGate.ShowDone(pending: 0, doneAgeSeconds: 3.1));
        }

        [Fact] public void Band_hidden_before_300ms() => Assert.False(DeployGate.BandVisible(workActive: true, workMs: 299, hasJob: false));
        [Fact] public void Band_shown_after_300ms_of_work() => Assert.True(DeployGate.BandVisible(workActive: true, workMs: 300, hasJob: false));
        [Fact] public void Band_shown_for_a_download_job() => Assert.True(DeployGate.BandVisible(workActive: false, workMs: 0, hasJob: true));
        [Fact] public void Band_hidden_when_idle() => Assert.False(DeployGate.BandVisible(workActive: false, workMs: 0, hasJob: false));
    }
}
