using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Hd2Mod;

namespace QuickDeploy
{
    /// <summary>Where the library deploys (core Targets, PluginTargets): a switch beside Deploy,
    /// shown only when a plugin offers a target ("官方 | HellForge"). Each
    /// target keeps its own list, so the list, its conflicts and its options are the target's;
    /// Deploy, Purge and Launch go to the target in use.</summary>
    public partial class MainWindow
    {
        /// <summary>The switch between the targets, at the top of the left column, above the
        /// library (beside Deploy it did not share its height, and the place was
        /// wrong); each target as wide as the other. Null when no plugin offers a target.</summary>
        UIElement TargetSwitch()
        {
            if (st == null) return null;
            var offers = st.TargetOffers.Where(o => o.Found || o.Id == st.Target).ToList();
            if (offers.Count == 0 && st.OnOfficial) return null;
            var all = new List<(string Id, string Title, string Tip)> { ("official", Texts.Get("target_official"), Texts.Get("target_official_tip")) };
            all.AddRange(offers.Select(o => (o.Id, o.Title, o.Found ? Texts.F("target_tip", o.Title) : o.Why)));
            if (!st.OnOfficial && all.All(a => a.Id != st.Target)) all.Add((st.Target, st.Target, Texts.F("target_no_plugin", st.Target)));
            var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = all.Count };
            foreach (var (id, title, tip) in all)
            {
                var rb = new RadioButton
                {
                    Content = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis }, Style = (Style)FindResource("Segment"),
                    GroupName = "deploy_target", IsChecked = id == (switchingTo ?? st.Target), ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                rb.Click += (s, e) => { if (id != st.Target) SwitchTarget(id, title); };
                row.Children.Add(rb);
            }
            return new Border
            {
                BorderBrush = B("Grid"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 5, 0, 20),   // 5: level with the list's Group | Order bar
                ToolTip = Texts.Get("target_switch_tip"), Child = row,
            };
        }

        /// <summary>A target switch on its way: the target chosen, until the first state read begun
        /// after it is drawn. Meanwhile the switch shows it lit, the bottom line says so and the
        /// list is dimmed (the read takes seconds, and with nothing changing
        /// the switch looked broken or stuck).</summary>
        string switchingTo, switchingTitle;
        int switchReadFrom;
        // from the click until the new list is drawn: the time the bottom line says it took (the
        // save alone is milliseconds, and "0.07 s" after a wait of seconds read as untrue)
        readonly System.Diagnostics.Stopwatch switchClock = new System.Diagnostics.Stopwatch();

        /// <summary>then: what is done to the library after the switch, in the same save.</summary>
        async void SwitchTarget(string id, string title, Action<Library> then = null)
        {
            if (switchingTo != null) return;
            // a batch's own dialog asks this: only another command or a quick change is in the way
            if (busy || waiting > 0) { SayBusy(); return; }
            Mark("switch target: clicked");
            switchingTo = id;
            switchingTitle = title;
            switchReadFrom = readsStarted;
            switchClock.Restart();
            if (st != null) RenderNav();
            Foot(Texts.F("target_switching", title), "Blue");
            ListArea.Opacity = 0.45;
            ListArea.IsHitTestVisible = false;
            UpdateTrayMenu();
            bool ok = await Act(() => Cli.Call(() =>
            {
                var lib = Library.Load();
                Targets.Switch(lib, id);
                then?.Invoke(lib);
                lib.Save();
                Mark("switch target: saved");
                return Texts.F("target_switched", title);
            }), false);                                   // said with the whole time it took, once shown (EndSwitching)
            if (!ok) EndSwitching(false);               // refused: no read is coming for it
        }

        /// <summary>After a state read is drawn: a switch ends once a read begun after it shows.</summary>
        void SwitchShown(int readNo)
        {
            if (switchingTo != null && readNo > switchReadFrom) EndSwitching(true);
            else UpdateTrayMenu();
        }

        void EndSwitching(bool switched)
        {
            if (switched && switchingTitle != null && st != null)
            {
                lastDone = Texts.F("took", Texts.F("target_switched", switchingTitle), Seconds(switchClock.Elapsed.TotalSeconds));
                FootState();
            }
            switchClock.Stop();
            switchingTo = switchingTitle = null;
            ListArea.Opacity = 1;
            ListArea.IsHitTestVisible = true;
            Mark("switch target: shown");
            if (st != null) RenderNav();
            UpdateTrayMenu();
        }

        /// <summary>A deploy to the plugin's target, in four counted stages: the plugin resolved,
        /// its deploy, the state read and that read's drawing. Every line says where it deploys,
        /// and the plugin's own host["progress"] words join the line after the target (a plugin
        /// supplies text, not a share: no percentage is invented for it).</summary>
        async Task<bool> DeployToTarget()
        {
            var host = PluginHostHere();
            // harness only: the old band-life fake, reporting through the callback below without
            // a plugin. No stages: there is no command and no state read here to end them.
            if (harnessTargetDeploy != null)
            {
                host["progress"] = (Action<string>)(t => Dispatcher.BeginInvoke(new Action(() => { NoteWork(); Foot(t, "Blue"); })));
                _ = Task.Run(() => harnessTargetDeploy(host));
                return true;
            }
            // a quick change's tail would share this deploy's stage counter: wait it out (a moment)
            for (int wait = 0; wait < 40 && (waiting > 0 || stages.Active) && !busy && !batching; wait++) await Task.Delay(50);
            if (BatchBusy) { SayBusy(); return false; }   // still in hand: said, not spliced onto its stages
            int op = StageBegin(4);
            string where = Texts.F("stage_deploy_target", st?.TargetTitle ?? st?.Target ?? Texts.Get("target_official"));
            string pluginSaid = null;
            StageShow(where, op);
            NoteWork();
            // what a long step does, in the foot while the deploy runs (HellForge compiling code
            // mods: the user, 2026-11-12, "部署时编译，显示进度"); called from the deploy's thread.
            // Each message keeps the same operation's band alive, and it stays the stage line's
            // detail from then on: the target and the plugin's last words, never a percentage.
            host["progress"] = (Action<string>)(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                pluginSaid = t;
                NoteWork();
                // an empty message leaves the target alone rather than a dangling separator
                StageShow(string.IsNullOrEmpty(pluginSaid) ? where : where + " · " + pluginSaid, op);
            })));
            var id = st.Target;
            // the state read the command starts finishes the last two stages, and only it
            stageParsed = () => { StageComplete(op); StageShow(null, op); };   // the drawing is in hand
            stageDrawn = () => { StageComplete(op); StageShow(null, op); StageEnd(op); };
            int reads = readsStarted;
            bool ok = await Act(() => Cli.Call(() =>
            {
                var offer = harnessTargetResolve != null ? harnessTargetResolve(host) : PluginTargets.Of(id, host);
                if (!offer.Found) throw new ModError(offer.Title + ": " + (offer.Why ?? ""), "target_missing", id);
                StageBoundary(op);              // the plugin is resolved: its deploy is in hand
                var r = harnessPluginTarget != null ? harnessPluginTarget(host) : PluginTargets.Deploy(offer, host);
                StageBoundary(op);              // the plugin is done: the state read is in hand
                var refused = Json.List(r, "refused").OfType<string>().ToList();
                if (refused.Count > 0)
                    Dispatcher.BeginInvoke(new Action(() => Dialog.Tell(this, Texts.Get("target_refused") + "\n" + string.Join("\n", refused))));
                return Json.Str(r, "said") ?? Texts.F("target_deployed", offer.Title);
            }), true);
            // a target refused before its state read (no plugin offers it, the plugin says why)
            // ends here rather than leave the band counting an operation nothing will move on
            if (stages.Active && !refreshing && readsStarted == reads)
            {
                stageParsed = null;
                stageDrawn = null;
                StageEnd(op);
            }
            return ok;
        }

        /// <summary>The target's game, as its plugin starts it; changes not deployed yet first, when asked.</summary>
        async Task LaunchTarget()
        {
            // every launch and what came of it in the log (a HellForge launch failed, and the log
            // said nothing)
            if (st.TargetRunning) { ManagerLog.Info("launch " + st.Target + ": a session is already running"); Dialog.Tell(this, Texts.F("target_running", st.TargetTitle)); return; }
            if (st.Pending > 0)
            {
                if (!Dialog.Ask(this, Texts.F("launch_ask", st.Pending), Texts.Get("deploy_launch"))) return;
                if (!await DeployToTarget()) { ManagerLog.Info("launch " + st.Target + ": not started, the deploy before it failed"); return; }
            }
            try
            {
                var host = PluginHostHere();
                var offer = PluginTargets.Of(st.Target, host);
                if (offer.Type.GetMethod("TargetLaunch") == null) { Dialog.Tell(this, Texts.F("target_no_launch", offer.Title)); return; }
                ManagerLog.Info("launch " + offer.Id + ": handed to " + offer.File);
                PluginFiles.Call(offer.Type, "TargetLaunch", this, host);
                Foot(Texts.F("target_launching", offer.Title), "Blue");
            }
            catch (Exception x) when (!(x is OutOfMemoryException))
            {
                ManagerLog.Warn("launch " + st.Target + " failed: " + x.Message);
                Dialog.Tell(this, x.Message);
            }
        }
    }
}

namespace QuickDeploy
{
    public partial class MainWindow
    {
        /// <summary>The left column's card for a plugin's target: where it deploys, whether the
        /// target is there and free, the way back to the official game, and taking out what this
        /// manager put in.</summary>
        void TargetSide(StackPanel card)
        {
            var head = new DockPanel();
            bool ok = st.TargetOffered && st.TargetFound && !st.TargetRunning;
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = B(ok ? "Blue" : "Yellow"), Margin = new Thickness(0, 3.5, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(dot, Dock.Left);
            head.Children.Add(dot);
            head.Children.Add(new TextBlock { Text = Texts.F("target_side", st.TargetTitle ?? st.Target), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            card.Children.Add(head);
            string why = !st.TargetOffered ? Texts.F("target_no_plugin", st.Target) : !st.TargetFound ? Texts.F("target_not_found", st.TargetTitle)
                       : st.TargetRunning ? Texts.F("target_running", st.TargetTitle) : Texts.F("target_side_note", st.TargetTitle);
            card.Children.Add(Small(why, new Thickness(0, 8, 0, 0)));
            var back = new Button
            {
                Content = new TextBlock { Text = Texts.Get("target_back"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                Style = (Style)FindResource("Ghost"), MinHeight = 36, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            back.Click += (s, e) => SwitchTarget("official", Texts.Get("target_official"));
            card.Children.Add(back);
            if (st.TargetOffered && st.TargetFound)
            {
                var purge = new Button
                {
                    Content = new TextBlock { Text = Texts.F("target_purge", st.TargetTitle), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                    Style = (Style)FindResource("Ghost"), MinHeight = 36, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                    IsEnabled = !st.TargetRunning,
                };
                purge.Click += Purge_Click;
                card.Children.Add(purge);
            }
            Nav.Children.Add(new Border { BorderBrush = B("Grid"), BorderThickness = new Thickness(1), Background = B("Ground700"), Padding = new Thickness(12), Child = card });
        }
    }
}

namespace QuickDeploy
{
    public partial class MainWindow
    {
        /// <summary>A mod for another target than the one in use (Mod.For): off here, its switch locked.</summary>
        bool ForElsewhere(ModRow m) => m.For != null && st != null && m.For != st.Target;

        /// <summary>Whether a mod's target is worth saying: always while a plugin offers a target;
        /// without one (the plugin removed), only for a mod made for a target no plugin offers,
        /// which is off and locked, so the player sees why (with the HellForge
        /// plugin removed, its switch and words stayed).</summary>
        bool ShowFor(ModRow m) => m.For != null && st != null && (st.TargetOffers.Count > 0 || m.For != "official");

        string fellBackFrom;

        /// <summary>The target in use is one no added plugin offers any more (the plugin removed):
        /// the library goes back to the official game, once, and says so. The target's list is
        /// kept (Targets.Switch), so adding the plugin again brings it back. Said in a dialog: the
        /// list in use changes under the player, and the status line is soon taken by other news.</summary>
        void FallBack(string gone)
        {
            if (fellBackFrom == gone) return;
            fellBackFrom = gone;
            var said = Texts.F("target_fell_back", TargetName(gone));
            bool switched = false;
            var act = Act(() => Cli.Call(() =>
            {
                var lib = Library.Load();
                if (Targets.Current(lib) == gone)
                {
                    Targets.Switch(lib, Targets.Official);
                    lib.Save();
                    switched = true;
                }
                return said;
            }), true, () => { if (switched) Dialog.Tell(this, said); else fellBackFrom = null; });
            // the window busy with something else: Act did nothing, so the next reading tries again
            if (act.IsCompleted && !act.Result) fellBackFrom = null;
        }

        /// <summary>Why a library mod is not in the list shown, as a sentence after a dialog's text
        /// ("" when it is shown): made for another target, or outside the profile in use.</summary>
        string HiddenNote(ModRow m)
        {
            if (m == null || st == null || m.Loader || InScope(m)) return "";
            if (ForElsewhere(m)) return "\n\n" + Texts.F("hidden_for", m.Name, TargetName(m.For));
            return "\n\n" + Texts.F("hidden_outside", m.Name, ProfileName(st.Profile ?? ""));
        }

        /// <summary>A mod dropped in again whose name a hidden library mod has (the list shows no
        /// row to right-click): its way back offered instead. Made for another target: a switch
        /// there, the mod put into that target's profile in use when outside it. Outside the
        /// profile in use: put into it. False when the mod is shown (the usual answer is said).</summary>
        bool DupeHidden(string name)
        {
            var m = st?.Mods.FirstOrDefault(x => x.Name == name);
            if (m == null || m.Loader || InScope(m)) return false;
            if (ForElsewhere(m))
            {
                var where = TargetName(m.For);
                if (!Dialog.Ask(this, Texts.F("add_dupe_for", name, where), Texts.F("add_dupe_switch", where))) return true;
                var id = m.Id;
                SwitchTarget(m.For, where, lib =>
                {
                    var mod = lib.Mods.FirstOrDefault(x => x.Id == id);
                    if (mod != null && lib.ProfilesOn && !Profiles.InProfile(lib, mod)) Profiles.Add(lib, new[] { mod });
                });
                return true;
            }
            var profile = ProfileName(st.Profile ?? "");
            if (Dialog.Ask(this, Texts.F("add_dupe_outside", name, profile), Texts.F("pf_add", profile)))
            {
                if (busy || waiting > 0) SayBusy();   // said, not run under a command or quick change (the batch asking is not in the way)
                else _ = Act(() => Cli.Run("profile-add", m.Id), false);
            }
            return true;
        }

        /// <summary>"仅官方", "仅 HellForge": in Chinese a Latin name gets a space before it.</summary>
        string ForTag(string id)
        {
            var name = TargetName(id);
            bool latin = name.Length > 0 && name[0] < 0x80 && char.IsLetter(name[0]);
            return Texts.F("for_tag", (latin && (Texts.Lang ?? "").StartsWith("zh") ? " " : "") + name);
        }

        /// <summary>A target's name for the player: Official, or the title its plugin gives it, or
        /// the title it had when a plugin last offered it (the plugin removed: "HellForge", not the
        /// id "hellforge").</summary>
        string TargetName(string id) =>
            id == null ? Texts.Get("for_both") : id == "official" ? Texts.Get("target_official")
            : st?.TargetOffers.FirstOrDefault(o => o.Id == id).Title ?? KnownTitle(id) ?? id;

        Dictionary<string, object> knownTitles;

        /// <summary>The titles plugins gave their targets, kept in gui.json ("target_titles"), so a
        /// mod made for a target whose plugin is gone is still named as it was.</summary>
        string KnownTitle(string id)
        {
            if (knownTitles == null)
            {
                try { knownTitles = Json.Obj(Store.Load("gui.json"), "target_titles") ?? new Dictionary<string, object>(); }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is FormatException) { knownTitles = new Dictionary<string, object>(); }
            }
            return knownTitles.TryGetValue(id, out var t) ? t as string : null;
        }

        /// <summary>The offered targets' titles remembered (only when one is new or changed).</summary>
        void RememberTitles()
        {
            if (st == null) return;
            var changed = st.TargetOffers.Where(o => !string.IsNullOrEmpty(o.Title) && KnownTitle(o.Id) != o.Title).ToList();
            if (changed.Count == 0) return;
            foreach (var o in changed) knownTitles[o.Id] = o.Title;
            try
            {
                var d = Store.Load("gui.json");
                d["target_titles"] = knownTitles;
                Store.Save("gui.json", d);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is FormatException) { }
        }

        /// <summary>The details' card: which target the mod is for (both, Official, a plugin's), and
        /// its other build when it has one. Only where a plugin offers a target, or the mod says one.</summary>
        UIElement ForPanel(ModRow m)
        {
            if (st == null || (st.TargetOffers.Count == 0 && !ShowFor(m))) return null;
            var other = m.Pair == null ? null : st.Mods.FirstOrDefault(x => x.Id == m.Pair);
            // its manifest says which targets it is for ("Targets"): nothing to choose, so no
            // card; its row says it ("仅限 HellForge"), and its other build
            // is still named
            if (m.ForDeclared && other == null) return null;
            var box = new StackPanel();
            if (!m.ForDeclared) AddChoice(box, m);
            if (other != null)
            {
                var line = new DockPanel { Margin = new Thickness(0, m.ForDeclared ? 0 : 10, 0, 0) };
                var unpair = new Button { Content = Texts.Get("pair_off"), Style = (Style)FindResource("Ghost"), MinHeight = 30, Padding = new Thickness(10, 0, 10, 0) };
                unpair.Click += (s, e) => _ = Act(() => Cli.Run("unpair", m.Id), false);
                DockPanel.SetDock(unpair, Dock.Right);
                line.Children.Add(unpair);
                line.Children.Add(new TextBlock { Text = Texts.F("pair_line", other.Name, TargetName(other.For)), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                box.Children.Add(line);
            }
            return Panel(box, new Thickness(0, 20, 0, 0));
        }

        /// <summary>The choice of target, for a mod whose manifest does not say it.</summary>
        void AddChoice(StackPanel box, ModRow m)
        {
            box.Children.Add(new TextBlock { Text = Texts.Get("for_head"), FontWeight = FontWeights.SemiBold });
            var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            var choices = new List<(string Value, string Title)> { ("both", Texts.Get("for_both")), ("official", Texts.Get("target_official")) };
            choices.AddRange(st.TargetOffers.Select(o => (o.Id, o.Title)));
            if (m.For != null && choices.All(c => c.Value != m.For)) choices.Add((m.For, m.For));
            row.Columns = choices.Count;
            foreach (var (value, title) in choices)
            {
                var rb = new RadioButton
                {
                    Content = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis }, Style = (Style)FindResource("Segment"),
                    GroupName = "for_" + m.Id, IsChecked = (m.For ?? "both") == value, HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                rb.Click += (s, e) => { if ((m.For ?? "both") != value) _ = Act(() => Cli.Run("for", m.Id, value), false); };
                row.Children.Add(rb);
            }
            // the space under the heading outside the frame: inside it, it pushed the choices down
            // from the frame's top
            box.Children.Add(new Border { BorderBrush = B("Grid"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 8, 0, 0), Child = row });
            box.Children.Add(Small(Texts.Get("for_note"), new Thickness(0, 8, 0, 0)));
        }

        /// <summary>A mod added whose Guid one in the library has, while a plugin offers a target:
        /// a new version of it, or the same mod's build for a target, beside it.</summary>
        async Task<CliResult> SameModOrNot(CliResult r)
        {
            var parts = r.Refused.Arg.Split('\n');
            if (parts.Length != 2) return r;
            var ids = parts[0].Split('|');
            var lib = Library.Load();
            var names = ids.Select(id => lib.Mods.FirstOrDefault(m => m.Id == id)?.Name).Where(n => n != null).ToList();
            var file = System.IO.Path.GetFileName(parts[1].TrimEnd('\\'));
            var answers = new List<(string Text, string[] Args)>();
            if (ids.Length == 1) answers.Add((Texts.Get("add_as_new_version"), new[] { "add", parts[1], "--replace" }));
            answers.Add((Texts.F("add_as_build", Texts.Get("target_official")), new[] { "add", parts[1], "--for", "official" }));
            foreach (var o in st?.TargetOffers ?? new List<(string Id, string Title, bool Found, string Why)>())
                answers.Add((Texts.F("add_as_build", o.Title), new[] { "add", parts[1], "--for", o.Id }));
            var labels = answers.Select(x => x.Text).Concat(new[] { Texts.Get("cancel") }).ToArray();
            var hidden = string.Concat(ids.Select(id => HiddenNote(st?.Mods.FirstOrDefault(m => m.Id == id))));
            int pick = Dialog.Choose(this, Texts.F("add_same_mod", file, string.Join(Texts.Get("sep_list"), names)) + hidden, labels);
            if (pick < 0 || pick >= answers.Count) return new CliResult { Code = 0, Out = "" };
            var args = answers[pick].Args;
            return await Exec(() => Cli.Run(args));
        }
    }
}
