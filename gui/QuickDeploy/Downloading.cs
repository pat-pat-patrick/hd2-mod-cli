using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Hd2Mod;

namespace QuickDeploy
{
    /// <summary>A thin progress bar in the window's colours: a share of its width filled, or, with
    /// no share known (unpacking, adding), a short piece running across it. A WPF ProgressBar
    /// would bring the system's own look.</summary>
    sealed class Bar : Grid
    {
        /// <summary>A known share eases into place over 280 ms, not in a jump that makes a fast
        /// download twitch; the slow packet shares this curve but not its length.</summary>
        static readonly IEasingFunction FillEase = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Frozen(CubicEase e) { e.Freeze(); return e; }

        readonly Border fill;
        readonly TranslateTransform slide = new TranslateTransform();
        readonly double sweepSeconds;
        double? share = 0;

        /// <summary>The colour (a resource key) and, when no share is known, how long the packet
        /// takes across: the footer's band is Yellow and slower than a download's bar.</summary>
        public Bar(double height, string brushKey = "Blue", double sweepSeconds = 1.3)
        {
            Height = height;
            this.sweepSeconds = sweepSeconds;
            ClipToBounds = true;
            Background = (Brush)Application.Current.Resources["Grid"];
            fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)Application.Current.Resources[brushKey], RenderTransform = slide, Width = 0 };
            Children.Add(fill);
            SizeChanged += (s, e) => Draw();
        }

        /// <summary>How much is done, 0 to 1; null while it cannot be said.</summary>
        public void Set(double? done)
        {
            if (done == share && done != null) return;
            bool wasMoving = share == null;
            share = done == null ? (double?)null : Math.Max(0, Math.Min(1, done.Value));
            if (share == null && wasMoving) return;
            Draw();
        }

        void Draw()
        {
            double w = ActualWidth;
            if (share != null)
            {
                slide.BeginAnimation(TranslateTransform.XProperty, null);
                slide.X = 0;
                double to = w * share.Value;
                if (Motion.On)
                    fill.BeginAnimation(Border.WidthProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(280)) { EasingFunction = FillEase });
                else { fill.BeginAnimation(Border.WidthProperty, null); fill.Width = to; }
                return;
            }
            fill.BeginAnimation(Border.WidthProperty, null);
            fill.Width = Math.Max(24, w * 0.3);
            if (!Motion.On) { slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = (w - fill.Width) / 2; return; }
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-fill.Width, w, TimeSpan.FromSeconds(sweepSeconds)) { RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    /// <summary>Every download the window makes, one at a time and with the window free:
    /// a Nexus Mods file, a mod's update from GitHub, GameBanana,
    /// ModWorkshop or a direct link, a file added from Find a mod. Each goes the same way:
    /// downloaded with its progress, unpacked, then put in the library in the changes' turn; the
    /// stage and a bar show in the footer, on the download page's card and, for Find a mod, in
    /// its own card.</summary>
    public partial class MainWindow
    {
        /// <summary>The download going now.</summary>
        sealed class Job
        {
            public string Title, Site;
            /// <summary>"download", "unpack", "add".</summary>
            public string Stage = "download";
            public long Done, Total;
            public readonly Stopwatch Clock = Stopwatch.StartNew();
            public readonly Stopwatch StageClock = Stopwatch.StartNew();
            public bool FromFind;
        }

        Job job;
        // the bars and words showing the job now (the footer's, the cards'): drawn anew with each page
        readonly List<(Bar Bar, TextBlock Words)> jobShown = new List<(Bar, TextBlock)>();
        Bar footBar;
        DispatcherTimer jobTicker;
        // one download at a time, apart from the queue of changes
        readonly SemaphoreSlim fetchGate = new SemaphoreSlim(1, 1);
        // the mods whose update is on its way: a second click waits for nothing
        readonly HashSet<string> fetching = new HashSet<string>();

        /// <summary>The job's stage in words.</summary>
        string JobWords(bool title = true)
        {
            var j = job;
            if (j == null) return "";
            string what;
            switch (j.Stage)
            {
                case "unpack": what = Texts.F("nx_unpacking", (int)j.StageClock.Elapsed.TotalSeconds); break;
                case "add": what = Texts.Get(j.FromFind ? "dl_adding_drop" : "nx_adding"); break;
                // the move package (MoveView): bytes read, of all of them
                case "pack":
                case "restore":
                    what = Texts.F("mv_progress", Texts.Size(j.Done), Texts.Size(j.Total), j.Total > 0 ? j.Done * 100 / j.Total : 0);
                    break;
                default:
                    what = j.Total > 0 ? Texts.F("dl_progress", j.Site, Texts.Size(j.Done), Texts.Size(j.Total), j.Done * 100 / j.Total)
                                       : Texts.F("dl_progress_n", j.Site, Texts.Size(j.Done));
                    break;
            }
            // the progress first: a long title is what the footer cuts short
            return title && !string.IsNullOrEmpty(j.Title) ? what + " · " + j.Title : what;
        }

        double? JobShare() => job == null ? 0 : (job.Stage == "download" || job.Stage == "pack" || job.Stage == "restore") && job.Total > 0
                                                ? job.Done / (double)job.Total : (double?)null;

        /// <summary>The footer's band: a job always, or a user operation with 300 ms or more of
        /// aggregated active work. The one writer of its visibility, called by every step and by
        /// the band's pulse. It fades out rather than snapping away, and takes no height.</summary>
        void BandSet()
        {
            if (BandHost == null) return;
            int workMs = (int)work.ElapsedMs(NowMs());
            bool visible = DeployGate.BandVisible(work.Active, workMs, job != null);
            bool wasVisible = bandVisible;
            if (visible)
            {
                bandHide?.Stop();
                bandVisible = true;
                if (band == null)
                {
                    band = new Bar(6, "Yellow", 2.4);
                    BandHost.Child = band;
                }
                // a real share always outranks the stage count: a download/move job's bytes, an
                // update check's i/n, the harness's known share; the stages fill only when none
                // of them can say how much is done
                band.Set(bandTestShare ?? bandShare ?? (job != null ? JobShare() : null) ?? stageShare);
                BandHost.Visibility = Visibility.Visible;
                if (!wasVisible) Motion.FadeTo(BandHost, 1, 120);
                // the footer's stage line rises with the band, never at the click: a fast
                // toggle under 300 ms keeps the footer's own line, and an operation that has
                // earned the band is named by the stage it is in, business detail and all
                if (!wasVisible && StageFoot())
                {
                    stageSaid = FootText.Text;
                    harnessStage?.Invoke(stageSaid);
                }
            }
            else if (bandVisible)
            {
                bandVisible = false;
                Motion.FadeTo(BandHost, 0, 200);
                bandHide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(210) };
                bandHide.Tick += (s, e) =>
                {
                    bandHide.Stop();
                    if (!bandVisible)
                    {
                        BandHost.Visibility = Visibility.Collapsed;
                        stageShare = null;      // the staged operation's last step has faded out
                    }
                };
                bandHide.Start();
            }
        }

        /// <summary>The update check's real i/n: an honest share for the band, with the percent
        /// and the count still to go in the footer. Nothing about the time is guessed. An
        /// automatic check (atStart) keeps only the footer: it must not show the band.</summary>
        void UpdateProgress(int i, int n, bool atStart)
        {
            int pct = n > 0 ? i * 100 / n : 0;
            Foot(Texts.F("up_progress", i, n, pct, n - i), "Blue");
            if (atStart) return;            // the window's own check says it in the footer only
            bandShare = n > 0 ? i / (double)n : 0;
            NoteWork();                     // notes the step, then BandSet draws the known share
        }

        /// <summary>The job as it stands, wherever it shows.</summary>
        void ShowJob()
        {
            if (footBar == null && FootText.Parent is DockPanel foot)
            {
                // beside the dot, before the words: always whole, whatever their length
                footBar = new Bar(4) { Width = 160, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
                DockPanel.SetDock(footBar, Dock.Left);
                foot.Children.Insert(foot.Children.IndexOf(FootText), footBar);
            }
            if (job == null)
            {
                fetchLine = null;
                if (footBar != null) footBar.Visibility = Visibility.Collapsed;
                BandSet();
                return;
            }
            var text = JobWords();
            var share = JobShare();
            fetchLine = text;
            Foot(text, "Blue");
            if (footBar != null) { footBar.Visibility = Visibility.Visible; footBar.Set(share); }
            foreach (var (bar, words) in jobShown)
            {
                bar.Set(share);
                if (words != null) words.Text = JobWords(false);
            }
            // a job's bytes are work too: carry their span into the operation so the band lives
            // past EndJob and the install/deploy/refresh that follows it, not just while the job runs
            NoteWork();
        }

        /// <summary>A bar and its words for a card, kept up to date while the job goes on.</summary>
        UIElement JobCard(double barHeight)
        {
            var panel = new StackPanel();
            var words = new TextBlock { FontFamily = Mono, FontSize = 13, Foreground = B("Blue"), TextWrapping = TextWrapping.Wrap, Text = JobWords(false) };
            var bar = new Bar(barHeight) { Margin = new Thickness(0, 10, 0, 0) };
            bar.Set(JobShare());
            panel.Children.Add(words);
            panel.Children.Add(bar);
            jobShown.Add((bar, words));
            return panel;
        }

        /// <summary>A download begun: waits for the one before it, then shows.</summary>
        async Task BeginJob(string title, string site, bool fromFind = false)
        {
            await fetchGate.WaitAsync();
            job = new Job { Title = title, Site = site, FromFind = fromFind };
            keptLine = null;    // a new download: the last kept archive's line is not this job's news
            jobTicker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            jobTicker.Tick += (s, e) => { if (job?.Stage == "unpack") ShowJob(); };
            jobTicker.Start();
            if (shownPage == "download") RenderDownloads();
            ShowJob();
        }

        /// <summary>The download's progress, from any thread; said at most every 128 KB.</summary>
        Action<long, long> JobProgress()
        {
            long shown = -1;
            var j = job;
            return (done, total) =>
            {
                if (done - shown < 128 * 1024 && done != total) return;
                shown = done;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (job != j) return;
                    j.Done = done; j.Total = total;
                    ShowJob();
                }));
            };
        }

        void JobStage(string stage)
        {
            if (job == null) return;
            job.Stage = stage;
            job.StageClock.Restart();
            ShowJob();
        }

        void EndJob()
        {
            jobTicker?.Stop();
            jobTicker = null;
            job = null;
            NoteWork();     // the job ended, the user's operation did not: keep the same band
            ShowJob();
            fetchGate.Release();
            if (shownPage == "download") RenderDownloads();
            Refresh();
        }

        /// <summary>A mod's newer version from GitHub, GameBanana, ModWorkshop or a direct link:
        /// downloaded and unpacked with the window free, then put in its place (its place in the
        /// order, on/off and options kept) in the changes' turn.</summary>
        async void FetchUpdate(ModRow m, UpdateInfo u)
        {
            if (!fetching.Add(m.Id)) return;
            try
            {
                bool github = m.Channel == "GitHub";
                // a member mod: its package, through the member's plugin, put in place by replace
                bool member = u.Channel == MemberPackages.Channel;
                await BeginJob(m.Name, member ? Texts.Get("site_members") : github ? "GitHub" : m.Channel ?? "");
                string file = null, page = null, unpacked = null, withIt = null;
                Mod mod = null;
                // a batch writing the library would take this file in the middle of its own
                // commands: the put is skipped and the download kept for the user (kept_archive)
                bool kept = false;
                try
                {
                    var progress = JobProgress();
                    var r = await Task.Run(() => Cli.Call(() =>
                    {
                        if (member) file = MemberPackages.Fetch(u.Download, Store.ModsDir(), progress);
                        else if (github) file = Updates.FetchGitHub(u, progress);
                        else (file, page) = Sites.FetchUpdate(m.Id, u, progress);
                        return "";
                    }));
                    if (r.Ok && member)
                    {
                        JobStage("add");
                        for (int wait = 0; wait < 40 && BatchBusy; wait++) await Task.Delay(50);
                        // a member package has no folder: its archive is the kept mod (DownloadKeep)
                        if (BatchBusy) { var keep = DownloadKeep.Of(file, null); Note(Texts.F("kept_archive", keep.Kept)); kept = true; }
                        else r = await Queued(() => Cli.Call(() =>
                        {
                            MemberPackages.Put(m.Id, file);
                            mod = System.Linq.Enumerable.FirstOrDefault(Library.Load().Mods, x => x.Id == m.Id);
                            return Texts.F("up_done", mod?.Name ?? m.Name, u.Latest);
                        }));
                    }
                    else if (r.Ok)
                    {
                        JobStage("unpack");
                        r = await Task.Run(() => Cli.Call(() => { unpacked = Ops.SourceFolder(file, Store.Config()); return ""; }));
                    }
                    if (!kept && r.Ok && !member)
                    {
                        JobStage("add");
                        for (int wait = 0; wait < 40 && BatchBusy; wait++) await Task.Delay(50);
                        if (BatchBusy)
                        {
                            // the folder is what was unpacked into the library: name it, not the zip, and
                            // drop the zip so the kept mod is not held twice (`Ops.Unpack` reuses an
                            // existing folder); DownloadKeep picks the folder and the drop when there is one
                            var keep = DownloadKeep.Of(file, unpacked);
                            Note(Texts.F("kept_archive", keep.Kept)); kept = true;
                            if (keep.DropArchive)
                            {
                                try { System.IO.File.Delete(file); } catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { }
                                file = null;
                            }
                        }
                        else r = await Queued(() => Cli.Call(() =>
                        {
                            mod = github ? Updates.PutGitHub(m.Id, u, file, unpacked) : Sites.PutUpdate(m.Id, page, file, unpacked);
                            return Texts.F("up_done", mod.Name, u.Latest);
                        }));
                    }
                    if (!kept && !Refused(r) && r.Ok)
                    {
                        lastDone = Texts.F("took", r.Out, Seconds(job.Clock.Elapsed.TotalSeconds));
                        updates.Remove(m.Id);
                        updated.Add(m.Id);
                        withIt = mod?.Id ?? m.Id;
                    }
                }
                finally
                {
                    if (file != null && !kept) try { System.IO.File.Delete(file); } catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { }
                    EndJob();
                }
                // what the new version needs, updated with it once its own job has ended
                if (withIt != null) PlanAfterUpdate(withIt);
            }
            finally { fetching.Remove(m.Id); }
        }
    }
}
