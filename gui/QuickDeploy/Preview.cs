using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Hd2Mod;

namespace QuickDeploy
{
    /// <summary>Space on a mod: a window of its own with its cover and its options at a size
    /// that shows their pictures. In the groups the options are chosen
    /// here, not in the details (a long list of them kept the details scrolling); in the order
    /// it is mostly for the pictures. Space or Esc closes it; the arrow keys move on to the next
    /// mod, as Finder's Quick Look does.</summary>
    public partial class MainWindow
    {
        Window preview;
        // the Tag of the layer that holds a picture and its hover ring (PictureOpensPreview)
        const string RingHost = "ringHost";

        /// <summary>A picture's frame given what it shows: under its hover ring when it has one.</summary>
        static void PictureSet(Border frame, UIElement shows)
        {
            if (frame.Child is Grid host && host.Tag as string == RingHost)
            {
                if (host.Children.Count > 1) host.Children.RemoveAt(0);
                host.Children.Insert(0, shows);
            }
            else frame.Child = shows;
        }
        // the name of a mod's picture that opens the preview: a second quick press on it renames nothing
        const string OpensPreview = "opensPreview";
        ScrollViewer previewScroll;
        string previewOf;
        // how many times the preview was drawn whole (PreviewOptsTest)
        int previewFills;
        // the options' cards drawn large, with their pictures at full size (Card)
        bool bigCards;
        readonly Dictionary<string, ImageSource> fullImages = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        void SpacePreview(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && preview != null && !e.Handled) { preview.Close(); e.Handled = true; return; }
            if (e.Key != Key.Space || e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
            if (busy || batching) return;       // a held window has no preview to open (the batch's controls must not lie)
            if (Body.Visibility != Visibility.Visible || gDragging || dragRow != null || st == null) return;
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is PasswordBox) return;
            if (st.Mods.All(m => m.Id != selectedId)) return;
            e.Handled = true;       // not the focused button's press
            if (preview != null) preview.Close(); else OpenPreview();
        }

        /// <summary>A mod's picture in the list opens its preview, as Space does, in the groups and
        /// in the order alike. The click chooses the mod first, as a click on
        /// its line does; the preview opens once that has been drawn.</summary>
        void PictureOpensPreview(FrameworkElement pic, ModRow m)
        {
            pic.Name = OpensPreview;
            pic.Cursor = Cursors.Hand;
            pic.ToolTip = Texts.Get("pv_pic_tip");
            // under the pointer a blue ring fades in over its frame, so it is clear what a click
            // there does. The ring lies over the grey line and
            // one pixel inside it: nothing around it moves. Its own layer over the picture, which
            // Later puts in under it once the cover is read (PictureSet)
            if (pic is Border frame && frame.Width > 0)
            {
                var host = new Grid { Tag = RingHost };
                var inner = frame.Child;
                frame.Child = null;
                if (inner != null) host.Children.Add(inner);
                var ring = new Border
                {
                    BorderBrush = B("Blue"), BorderThickness = new Thickness(2), Margin = new Thickness(-1),
                    Opacity = 0, IsHitTestVisible = false,
                };
                host.Children.Add(ring);
                frame.Child = host;
                frame.MouseEnter += (s, e) => Motion.FadeTo(ring, 1, 100);
                frame.MouseLeave += (s, e) => Motion.FadeTo(ring, 0, 160);
                // made under the pointer (drawn anew after a click on it): lit from its first frame
                frame.Loaded += (s, e) => { if (frame.IsMouseOver) ring.Opacity = 1; };
            }
            // the press is taken here and the release at the window: in the order the line is a
            // button, which takes the mouse when pressed, and the release never reached the picture
            // (a click on a picture in the order did nothing)
            pic.PreviewMouseLeftButtonDown += (s, e) => { picDown = e.ClickCount == 1 ? (pic, m) : (null, null); };
            if (!picUpHooked)
            {
                picUpHooked = true;
                AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => PictureReleased()), true);
            }
        }

        // the picture pressed last (PictureOpensPreview), until the release
        (FrameworkElement Pic, ModRow Mod) picDown;
        bool picUpHooked;
        // where the pointer is over an element; a test sets its own, as its window is off the screen
        // and the real pointer elsewhere
        internal Func<FrameworkElement, Point> PointerOn = el => Mouse.GetPosition(el);

        /// <summary>The left button let go anywhere: on the picture pressed, its mod's preview opens,
        /// once the click has chosen the mod and been drawn (the order's line is a button, drawn anew
        /// by the click, and focus leaving it made the window active again, which closes the
        /// preview). Not after a drag, nor when the pointer left the picture first, nor while the
        /// window is held (the release can come after a batch started, as Space's guard does).</summary>
        void PictureReleased()
        {
            var (pic, m) = picDown;
            picDown = (null, null);
            if (pic == null || gDragging || dragRow != null || !pic.IsVisible) return;
            if (busy || batching) return;   // a held window has no preview to open, as Space (a release can come after a batch started)
            var at = PointerOn(pic);
            if (at.X < 0 || at.Y < 0 || at.X >= pic.ActualWidth || at.Y >= pic.ActualHeight) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (st == null || selectedId != m.Id || st.Mods.All(x => x.Id != m.Id)) return;
                if (preview == null) OpenPreview(); else preview.Activate();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        void OpenPreview()
        {
            preview = new Window
            {
                Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Width = Math.Max(640, Math.Min(1100, ActualWidth - 160)), Height = Math.Max(480, ActualHeight - 160),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = B("Ground700"), BorderBrush = B("Grid"), BorderThickness = new Thickness(1),
                FontFamily = (FontFamily)FindResource("Ui"), Foreground = B("Ink"), Title = Texts.Get("window"),
            };
            preview.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Space || e.Key == Key.Escape) { e.Handled = true; preview.Close(); return; }
                if (e.Key != Key.Up && e.Key != Key.Down && e.Key != Key.Left && e.Key != Key.Right) return;
                e.Handled = true;
                if (groupView) GroupKeys(this, e);
                else if (e.Key == Key.Up || e.Key == Key.Down)
                {
                    var mods = Seen().ToList();
                    int i = mods.FindIndex(x => x.Id == selectedId);
                    int j = Math.Max(0, Math.Min(mods.Count - 1, i + (e.Key == Key.Down ? 1 : -1)));
                    if (mods.Count > 0 && j != i)
                    {
                        selectedId = mods[j].Id;
                        picked.Clear();
                        RenderList();
                        RenderDetail();
                        if (rows.TryGetValue(selectedId, out var r)) r.Row.BringIntoView();
                    }
                }
            };
            // a click anywhere outside it closes it, the manager's own window too, as a menu does;
            // with it open behind the window, Esc reached the window and left it open
            // (after the deactivation is done: a window closing deactivates too, and closing it again then fails)
            preview.Deactivated += (s, e) => Dispatcher.BeginInvoke(new Action(() => preview?.Close()));
            preview.Closed += (s, e) => { preview = null; previewOf = null; Activate(); };
            FillPreview();
            preview.Show();
        }

        /// <summary>Everything the preview of a mod shows, as one string: the same, and it is not
        /// drawn again (PreviewSig).</summary>
        string previewSig;

        string PreviewSig(ModRow m)
        {
            if (m == null) return Texts.Lang;
            var sb = new System.Text.StringBuilder();
            void Add(object x) => sb.Append(x).Append('\u001f');
            Add(Texts.Lang); Add(m.Id); Add(m.Name); Add(m.Icon); Add(m.Enabled); Add(m.InProfile); Add(st.ProfilesOn); Add(m.ShownVersion); Add(m.SiteAuthor); Add(m.Description);
            Add(m.Chosen); Add(m.Choices); Add(m.Files.Count); Add(m.DeployBytes);
            foreach (var o in m.Options)
            {
                Add(o.Name); Add(o.Enabled); Add(o.Icon); Add(o.Files); Add(o.Bytes); Add(o.Description); Add(string.Join("|", o.Clashes));
                foreach (var s in o.Subs) { Add(s.Name); Add(s.Enabled); Add(s.Icon); Add(s.Files); Add(s.Bytes); Add(s.Description); Add(string.Join("|", s.Clashes)); }
            }
            return sb.ToString();
        }

        /// <summary>The preview drawn again for the mod chosen now (a click in it, a state read, an
        /// arrow key); its scroll kept while it is the same mod. Not drawn again when nothing it
        /// shows has changed: the state read after each click drew it whole, and for one frame it
        /// stood at the top before its place came back.</summary>
        void FillPreview()
        {
            if (preview == null) return;
            var m = st?.Mods.FirstOrDefault(x => x.Id == selectedId);
            var sig = PreviewSig(m);
            if (m?.Id == previewOf && sig == previewSig && preview.Content != null) return;
            previewSig = sig;
            previewFills++;
            double keep = m != null && m.Id == previewOf && previewScroll != null ? previewScroll.VerticalOffset : 0;
            previewOf = m?.Id;
            var root = new DockPanel();
            var tape = new Border { Height = 3, Background = B("Yellow") };
            DockPanel.SetDock(tape, Dock.Top);
            root.Children.Add(tape);
            if (m == null)
            {
                root.Children.Add(new TextBlock { Text = Texts.Get("pv_none"), Foreground = B("Muted"), Margin = new Thickness(28) });
                preview.Content = WithClose(root);
                return;
            }

            // the cover, the name and what the author says
            var head = new DockPanel { Margin = new Thickness(28, 24, 28, 16), Background = Brushes.Transparent };
            head.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) preview.DragMove(); };
            var cover = new Border { Width = 220, Height = 220, BorderBrush = B("Grid"), BorderThickness = new Thickness(1), Background = B("Ground900"),
                                     Child = Full(m.Icon) ?? Picture(m.Icon, GlyphMod, 0, m.Enabled ? "Blue" : "Muted", 64) };
            DockPanel.SetDock(cover, Dock.Left);
            head.Children.Add(cover);
            // the name keeps clear of the close button in the corner
            var words = new StackPanel { Margin = new Thickness(24, 0, 36, 0) };
            words.Children.Add(new TextBlock { Text = m.Name, FontSize = 26, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            var facts = new List<string>();
            if (m.ShownVersion != null) facts.Add(V(m.ShownVersion));
            if (m.SiteAuthor != null) facts.Add(Texts.F("by_author", m.SiteAuthor));
            if (facts.Count > 0) words.Children.Add(new TextBlock { Text = string.Join(" · ", facts), FontSize = 13, Foreground = B("Muted"), Margin = new Thickness(0, 4, 0, 0) });
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var sw = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = m.Enabled, VerticalAlignment = VerticalAlignment.Center };
            sw.Click += (s, e) =>
            {
                bool on = sw.IsChecked == true;
                if (on && st.ProfilesOn && !m.InProfile) { Run("profile-add", m.Id); return; }
                Change(m.Id, c => c.Enabled = on, on ? "enable" : "disable", m.Id);
            };
            line.Children.Add(sw);
            line.Children.Add(new TextBlock { Text = Texts.Get(m.Enabled ? "pv_on" : "pv_off"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
            words.Children.Add(line);
            if (!string.IsNullOrWhiteSpace(m.Description))
                words.Children.Add(new TextBlock { Text = m.Description.Trim(), FontSize = 14, Foreground = B("Ink"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) });
            head.Children.Add(words);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);
            var rule = new Border { Height = 1, Background = B("Grid") };
            DockPanel.SetDock(rule, Dock.Top);
            root.Children.Add(rule);

            // the options, their pictures large
            var body = new StackPanel { Margin = new Thickness(28, 16, 20, 24) };
            if (m.Options.Count == 0) body.Children.Add(new TextBlock { Text = Texts.Get("no_options"), Foreground = B("Muted") });
            else
            {
                body.Children.Add(new TextBlock { Text = Texts.F("opts_some", m.Chosen, m.Choices), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
                bigCards = true;
                try
                {
                    if (Options(m) is FrameworkElement opts) { opts.Margin = new Thickness(0); body.Children.Add(opts); }
                }
                finally { bigCards = false; }
            }
            previewScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = body };
            root.Children.Add(previewScroll);
            preview.Content = WithClose(root);
            // the place kept before the first frame is drawn: put back later, the new page showed
            // its top for a frame and then jumped
            if (keep > 0)
            {
                preview.UpdateLayout();
                previewScroll.ScrollToVerticalOffset(keep);
                previewScroll.UpdateLayout();
            }
        }

        /// <summary>The preview's content with a close button in its top right corner, the main
        /// window's own (with only Space, Esc or a click outside to close
        /// it, a player could be lost); the keys are named in its tip.</summary>
        UIElement WithClose(UIElement content)
        {
            var x = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), StrokeThickness = 1.2 };
            var close = new Button
            {
                Name = PreviewClose, Style = (Style)FindResource("CaptionClose"), Content = x, Height = 40, Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 0, 0), ToolTip = Texts.Get("pv_close"),
            };
            System.Windows.Automation.AutomationProperties.SetName(close, Texts.Get("pv_close"));
            x.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = close });
            close.Click += (s, e) => preview?.Close();
            var g = new Grid();
            g.Children.Add(content);
            g.Children.Add(close);
            return g;
        }

        const string PreviewClose = "previewClose";

        /// <summary>The width the preview's pictures are decoded to. The cover and the cards are
        /// 220 wide, 512 px is sharp up to 230 % scaling; at 1024 a mod's 600 px pictures were
        /// enlarged to 5 MB each.</summary>
        const int FullWidth = 512;
        readonly Dictionary<string, System.Threading.Tasks.Task<ImageSource>> fullReading = new Dictionary<string, System.Threading.Tasks.Task<ImageSource>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A picture large, for the preview; null when there is none or it cannot be read.
        /// Not read yet: the list's 256 px copy shows at once and the large one comes in when it has
        /// been read off the window's thread (all of a mod's pictures read at once held the
        /// preview's opening, 0.6 s for 41).</summary>
        FrameworkElement Full(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (fullImages.TryGetValue(file, out var img)) return img == null ? null : new Image { Source = img, Stretch = Stretch.Uniform };
            var small = LoadImage(file);
            if (small == null) return null;
            var shown = new Image { Source = small, Stretch = Stretch.Uniform };
            FullLater(shown, file);
            return shown;
        }

        async void FullLater(Image shown, string file)
        {
            if (!fullReading.TryGetValue(file, out var reading))
                fullReading[file] = reading = System.Threading.Tasks.Task.Run(() =>
                {
                    try { return (ImageSource)Open(file, FullWidth); }
                    catch (Exception e) when (e is System.IO.IOException || e is NotSupportedException || e is UriFormatException || e is ArgumentException
                                              || e is UnauthorizedAccessException || e is InvalidOperationException || e is FormatException) { return null; }
                });
            var img = await reading;
            fullReading.Remove(file);
            fullImages[file] = img;
            if (img != null) shown.Source = img;
        }

        /// <summary>HD2QD_CLICK_TEST=preview (pictures only): the preview of the mod chosen at the
        /// start (--select), open.</summary>
        void PreviewTest()
        {
            var which = Environment.GetEnvironmentVariable("HD2QD_CLICK_TEST");
            if (which == "menudump")
            {
                // "menudump": two mods of one group taken, their menu in both views as text to HD2QD_WHEEL_OUT
                var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                tm.Tick += (s0, e0) =>
                {
                    tm.Stop();
                    var two = st.Mods.Where(x => x.Group != null && x.Enabled).GroupBy(x => x.Group).First(g => g.Count() >= 2).Take(2).ToList();
                    var log = new System.Text.StringBuilder();
                    foreach (var view in new[] { true, false })
                    {
                        groupView = view;
                        picked.Clear();
                        foreach (var x in two) picked.Add(x.Id);
                        selectedId = two[0].Id;
                        log.AppendLine("== " + (view ? "groups" : "order") + ", two taken");
                        foreach (var it in Menu(two[0]).Items)
                            log.AppendLine("  " + (it is MenuItem mi ? mi.Header : "--"));
                        picked.Clear();
                        log.AppendLine("== " + (view ? "groups" : "order") + ", one");
                        foreach (var it in Menu(two[0]).Items)
                            log.AppendLine("  " + (it is MenuItem mi ? mi.Header : "--"));
                    }
                    var path = Environment.GetEnvironmentVariable("HD2QD_WHEEL_OUT");
                    if (path != null) System.IO.File.WriteAllText(path, log.ToString());
                };
                tm.Start();
                return;
            }
            if (which == "deletemod")
            {
                // "deletemod" (pictures only): the chosen mod's Delete clicked, the first question
                // of this window (it came up with only its buttons)
                var tx = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                tx.Tick += (s0, e0) =>
                {
                    tx.Stop();
                    var m = st.Mods.FirstOrDefault(x => x.Id == selectedId) ?? st.Mods.First();
                    DeleteFromDisk(m);
                };
                tx.Start();
                return;
            }
            if (which == "deletegroup")
            {
                // "deletegroup" (pictures only): a folder's menu opened and its Delete clicked, as a
                // hand does, the first time in this window
                var td = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                td.Tick += (s0, e0) =>
                {
                    td.Stop();
                    var g = st.Groups.First(x => x.Parent == null);
                    var folder = GroupCols.Children.OfType<Border>().SelectMany(c => ((StackPanel)((ScrollViewer)c.Child).Content).Children.OfType<Border>())
                        .First(b => b.Tag is GroupDrop d && d.Group == g.Id);
                    var menu = folder.ContextMenu;
                    menu.PlacementTarget = folder;
                    menu.IsOpen = true;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var del = menu.Items.OfType<MenuItem>().Last();
                        del.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, del));
                    }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                };
                td.Start();
                return;
            }
            if (which == "previewclosebtn")
            {
                // "previewclosebtn": the preview opened; what lies under the middle of its close button
                // (nothing may cover it), the preview pictured as it is and with the button lit as the
                // pointer lights it; then the button pressed and let go as the mouse sends it, and
                // whether the preview is still open. Text to HD2QD_WHEEL_OUT, pictures beside it
                var tc = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                tc.Tick += async (s0, e0) =>
                {
                    tc.Stop();
                    var path = Environment.GetEnvironmentVariable("HD2QD_WHEEL_OUT");
                    var lines = new List<string>();
                    try
                    {
                        OpenPreview();
                        await System.Threading.Tasks.Task.Delay(800);
                        lines.Add("open: " + (preview != null));
                        var content = (FrameworkElement)preview.Content;
                        var btn = Motion.Under<Button>(content).Single(b => b.Name == PreviewClose);
                        var mid = btn.TranslatePoint(new Point(btn.ActualWidth / 2, btn.ActualHeight / 2), content);
                        DependencyObject hit = VisualTreeHelper.HitTest(content, mid)?.VisualHit;
                        while (hit != null && !(hit is Button)) hit = VisualTreeHelper.GetParent(hit);
                        lines.Add("under its middle: " + (hit == btn ? "the close button" : hit?.ToString() ?? "nothing"));
                        var corner = btn.TranslatePoint(new Point(btn.ActualWidth, 0), content);
                        lines.Add(string.Format("button {0}x{1}, its top right at {2},{3} of {4}x{5}", btn.ActualWidth, btn.ActualHeight, corner.X, corner.Y, content.ActualWidth, content.ActualHeight));
                        lines.Add("tip: " + btn.ToolTip);
                        void Picture(string name)
                        {
                            preview.UpdateLayout();
                            var w = (int)preview.ActualWidth; var h = (int)preview.ActualHeight;
                            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                            bmp.Render(preview);
                            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                            using (var f = System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), name))) enc.Save(f);
                        }
                        Picture("preview_close.png");
                        btn.Background = B("Yellow"); btn.Foreground = B("TapeInk");
                        Picture("preview_close_lit.png");
                        btn.ClearValue(Control.BackgroundProperty); btn.ClearValue(Control.ForegroundProperty);
                        // pressed and let go: the press as the mouse sends it, the button taking the mouse
                        // as a real press makes it (a raised one leaves the real button up)
                        var down = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
                        btn.RaiseEvent(down);
                        btn.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
                        btn.CaptureMouse();
                        typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("SetIsPressed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(btn, new object[] { true });
                        btn.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseUpEvent });
                        btn.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
                        await System.Threading.Tasks.Task.Delay(500);
                        lines.Add("open after the click: " + (preview != null));
                        // a mod with no options and one with a long name: the name keeps clear of the button
                        var longest = st.Mods.OrderByDescending(x => x.Name.Length).First();
                        selectedId = longest.Id; RenderList(); RenderDetail();
                        OpenPreview();
                        await System.Threading.Tasks.Task.Delay(800);
                        content = (FrameworkElement)preview.Content;
                        btn = Motion.Under<Button>(content).Single(b => b.Name == PreviewClose);
                        var name = Motion.Under<TextBlock>(content).First(t => t.Text == longest.Name);
                        var nameRight = name.TranslatePoint(new Point(name.ActualWidth, 0), content).X;
                        var btnLeft = btn.TranslatePoint(new Point(0, 0), content).X;
                        lines.Add(string.Format("longest name ({0} letters) ends at {1:0}, the button starts at {2:0}: {3}", longest.Name.Length, nameRight, btnLeft, nameRight <= btnLeft ? "clear" : "UNDER THE BUTTON"));
                        Picture("preview_close_long.png");
                        preview.Close();
                    }
                    catch (Exception x) { lines.Add(x.GetType().Name + " " + x.Message + " " + x.StackTrace); }
                    if (path != null) System.IO.File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n");
                };
                tc.Start();
                return;
            }
            if (which == "previewopts") { PreviewOptsTest(); return; }
            if (which != "preview" && which != "previewclose") return;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                OpenPreview();
                if (which != "previewclose") return;
                // "previewclose": the manager's window taken back, as a click on it does; then whether
                // the preview is still open goes to HD2QD_WHEEL_OUT
                var t2 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                t2.Tick += (s2, e2) =>
                {
                    t2.Stop();
                    bool before = preview != null;
                    Activate();
                    var t3 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    t3.Tick += (s3, e3) =>
                    {
                        t3.Stop();
                        var path = Environment.GetEnvironmentVariable("HD2QD_WHEEL_OUT");
                        if (path != null) System.IO.File.WriteAllText(path, "open before " + before + "\nopen after " + (preview != null) + "\n");
                    };
                    t3.Start();
                };
                t2.Start();
            };
            t.Start();
        }

        /// <summary>HD2QD_CLICK_TEST=previewopts: the preview of the mod whose name holds HD2QD_SELECT,
        /// opened twice and timed; then in the middle of its options a group unfolded, one of its
        /// cards chosen and its switch turned, as the player does (unfolding
        /// was slow, and the place in the list ran off). After each, on every
        /// frame for a while, the scroll offset, where the group's heading stands and how often the
        /// preview was drawn whole. Text to HD2QD_WHEEL_OUT.</summary>
        void PreviewOptsTest()
        {
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            t.Tick += async (s0, e0) =>
            {
                t.Stop();
                var path = Environment.GetEnvironmentVariable("HD2QD_WHEEL_OUT");
                var lines = new List<string>();
                try
                {
                    for (int w = 0; w < 60 && st == null; w++) await System.Threading.Tasks.Task.Delay(500);
                    lines.Add("state " + (st != null));
                    var want = Environment.GetEnvironmentVariable("HD2QD_SELECT") ?? "";
                    var m = st.Mods.First(x => x.Name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 && x.Options.Count > 0);
                    lines.Add("mod\t" + m.Name + "\toptions " + m.Options.Count + ", cards " + m.Options.Sum(o => Math.Max(1, o.Subs.Count)));
                    selectedId = m.Id; picked.Clear(); RenderList(); RenderDetail();
                    await System.Threading.Tasks.Task.Delay(800);

                    System.Threading.Tasks.Task<long> NextFrame(System.Diagnostics.Stopwatch c)
                    {
                        var done = new System.Threading.Tasks.TaskCompletionSource<long>();
                        EventHandler f = null;
                        f = (s, e) => { CompositionTarget.Rendering -= f; done.TrySetResult(c.ElapsedMilliseconds); };
                        CompositionTarget.Rendering += f;
                        return done.Task;
                    }
                    FrameworkElement Content() => preview?.Content as FrameworkElement;
                    Button Toggle(string key) => Content() == null ? null
                        : Motion.Under<Button>(Content()).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "fold:" + key);
                    async System.Threading.Tasks.Task Watch(string key, int ms)
                    {
                        var c = System.Diagnostics.Stopwatch.StartNew();
                        int fills = previewFills;
                        string last = null;
                        long prev = 0, worst = 0, worstAt = 0;
                        var done = new System.Threading.Tasks.TaskCompletionSource<bool>();
                        EventHandler f = null;
                        f = (s, e) =>
                        {
                            long nowMs = c.ElapsedMilliseconds;
                            if (nowMs - prev > worst) { worst = nowMs - prev; worstAt = prev; }
                            prev = nowMs;
                            if (preview == null || c.ElapsedMilliseconds > ms)
                            {
                                CompositionTarget.Rendering -= f;
                                lines.Add(string.Format("   longest wait between frames {0} ms, from {1} ms", worst, worstAt));
                                done.TrySetResult(true);
                                return;
                            }
                            var tog = Toggle(key);
                            string y = tog == null || !tog.IsVisible ? "-" : tog.TranslatePoint(new Point(0, 0), Content()).Y.ToString("0");
                            var now = string.Format("offset {0:0}  extent {1:0}  heading at y {2}  drawn whole {3}", previewScroll?.VerticalOffset, previewScroll?.ExtentHeight, y, previewFills - fills);
                            if (now != last) { lines.Add(string.Format("   {0,5} ms  {1}", c.ElapsedMilliseconds, now)); last = now; }
                        };
                        CompositionTarget.Rendering += f;
                        await done.Task;
                    }

                    foreach (var round in new[] { "open (first)", "open (again)" })
                    {
                        if (preview != null) { preview.Close(); await System.Threading.Tasks.Task.Delay(500); }
                        var c = System.Diagnostics.Stopwatch.StartNew();
                        OpenPreview();
                        long built = c.ElapsedMilliseconds;
                        long frame = await NextFrame(c);
                        lines.Add(string.Format("{0}\tbuilt {1} ms\tfirst frame {2} ms", round, built, frame));
                        await System.Threading.Tasks.Task.Delay(1000);
                        lines.Add("   still open after 1 s: " + (preview != null));
                    }

                    // a group in the middle, folded, scrolled to the middle of the window
                    var groups = m.Options.Select((o, k) => (o, k)).Where(x => x.o.Subs.Count > 1).ToList();
                    var (go, gi) = groups[groups.Count / 2];
                    lines.Add("group\t" + go.Name + "\ton " + go.Enabled);
                    var toggle = Toggle(go.Name);
                    var head = (FrameworkElement)VisualTreeHelper.GetParent(toggle);
                    while (!(head is DockPanel)) head = (FrameworkElement)VisualTreeHelper.GetParent(head);
                    bool folded = ((RotateTransform)((System.Windows.Shapes.Path)toggle.Content).RenderTransform).Angle == 0;
                    if (!folded) { toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await System.Threading.Tasks.Task.Delay(300); }
                    preview.UpdateLayout();
                    var at = toggle.TranslatePoint(new Point(0, 0), (UIElement)previewScroll.Content).Y;
                    previewScroll.ScrollToVerticalOffset(Math.Max(0, at - previewScroll.ViewportHeight / 2));
                    await System.Threading.Tasks.Task.Delay(500);

                    var c2 = System.Diagnostics.Stopwatch.StartNew();
                    toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    long took = c2.ElapsedMilliseconds;
                    lines.Add(string.Format("unfold\tclick {0} ms\tframe {1} ms", took, await NextFrame(c2)));
                    await Watch(go.Name, 1500);

                    // one of its cards not chosen, clicked
                    var box = (Panel)VisualTreeHelper.GetParent(head);
                    var cards = box.Children.Cast<UIElement>().SkipWhile(x => x != head).OfType<WrapPanel>().First();
                    int j = go.Subs.FindIndex(x => !x.Enabled);
                    var card = (Button)cards.Children[j];
                    var c3 = System.Diagnostics.Stopwatch.StartNew();
                    card.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    lines.Add(string.Format("card {0}\tclick {1} ms\tframe {2} ms", go.Subs[j].Name, c3.ElapsedMilliseconds, await NextFrame(c3)));
                    await Watch(go.Name, 4000);

                    // the group's own switch, turned
                    var sw = Motion.Under<CheckBox>(Toggle(go.Name) is Button tg ? (DependencyObject)VisualTreeHelper.GetParent(tg) : Content()).First();
                    var c4 = System.Diagnostics.Stopwatch.StartNew();
                    sw.IsChecked = sw.IsChecked != true;
                    sw.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    lines.Add(string.Format("switch {0}\tclick {1} ms\tframe {2} ms", sw.IsChecked == true ? "on" : "off", c4.ElapsedMilliseconds, await NextFrame(c4)));
                    await Watch(go.Name, 4000);
                }
                catch (Exception x) { lines.Add(x.GetType().Name + " " + x.Message + " " + x.StackTrace); }
                if (path != null) System.IO.File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n");
                Environment.Exit(0);
            };
            t.Start();
        }
    }
}
