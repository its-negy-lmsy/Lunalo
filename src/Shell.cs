using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Lunalo
{
    partial class Shell : Window
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr h, int id);
        readonly Journal journal = new Journal();
        Options o = Disk.Read<Options>("settings.dat");
        Engine engine;
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        DateTime? push;
        readonly Voice mic = new Voice();
        readonly SemaphoreSlim serial = new SemaphoreSlim(1);
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Stopwatch since = new Stopwatch();
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        Design d;
        IntPtr handle, window;
        CancellationTokenSource current, preheat;
        TaskCompletionSource<bool> review;
        Window mark, prefs;
        TextBox input;
        TextBlock state, detail, screenStatus;
        Button talk, eye, keyboard;
        Border composer;
        StackPanel consent;
        bool typing;
        ScrollViewer answer;
        StackPanel approval;
        Border[] bars;
        Grid editor;
        Phase phase;
        bool small, observing, hands, testing;
        Frame latest;
        DateTime nextSample, hideMark;
        double elapsed;
        string hotkeyError = "";
        public Shell(string[] args)
        {
            testing = args.Contains("--ui-test");
            if (!o.VoiceSetup)
            {
                o.Hands = o.Speak = o.Neural = true;
                o.Light = true;
                o.Voice = "";
            }
            mic.Stream.Started += Interrupt;
            if (!o.Silver) { o.Light = true; o.Silver = true; }
            Title = "Lunalo";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath).Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(48, 48));
            journal.Trim(o.Days);
            Build();
            SourceInitialized += (s, e) =>
            {
                handle = Design.Protect(this);
                if (testing)
                    return;
                HwndSource.FromHwnd(handle).AddHook(Hook);
                if (!RegisterHotKey(handle, 1, 0x4003, 0x20))
                    hotkeyError += "Show shortcut unavailable. ";
                if (!RegisterHotKey(handle, 2, 0x4003, 0x58))
                    hotkeyError += "Stop shortcut unavailable. ";
                if (!RegisterHotKey(handle, 3, 0x4003, 0x4D))
                    hotkeyError += "Microphone shortcut unavailable.";
            };
            Loaded += async (s, e) =>
            {
                if (testing)
                {
                    await UiTest();
                    return;
                }

                tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
                tray.Text = "Lunalo";
                tray.ContextMenuStrip = new Forms.ContextMenuStrip();
                tray.ContextMenuStrip.Items.Add("Show Lunalo", null, (a, b) => Reveal());
                tray.ContextMenuStrip.Items.Add("Stop", null, (a, b) => Stop());
                tray.ContextMenuStrip.Items.Add("Settings", null, (a, b) => Settings());
                tray.ContextMenuStrip.Items.Add("Quit", null, (a, b) => Close());
                tray.DoubleClick += (a, b) => Reveal();
                tray.Visible = true;
                timer.Interval = TimeSpan.FromMilliseconds(30);
                timer.Tick += (a, b) => Tick();
                timer.Start();
                if (hotkeyError != "")
                    ShowText(hotkeyError);
                if (!o.VoiceSetup) AskStartup();
                else if (o.StartVoice && o.Hands) { o.Mic = true; Talk(); }
                Design.Fade((UIElement)Content);
            };
            Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - 434) / 2;
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 168;
            SizeChanged += (s, e) =>
            {
                if (e.PreviousSize.Height > 0 && e.HeightChanged)
                    Top -= e.NewSize.Height - e.PreviousSize.Height;
                if (e.PreviousSize.Width > 0 && e.WidthChanged)
                    Left -= (e.NewSize.Width - e.PreviousSize.Width) / 2;
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Stop();
                    e.Handled = true;
                }
            };
            Closed += (s, e) =>
            {
                timer.Stop();
                Stop();
                engine.Dispose();
                tray.Dispose();
                if (!testing)
                    for (int i = 1; i <= 3; i++)
                        UnregisterHotKey(handle, i);
            };
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Program.ShowMessage && msg != 0)
            {
                Reveal();
                handled = true;
            }

            if (msg == 0x312)
            {
                handled = true;
                if (w.ToInt32() == 1)
                {
                    Track();
                    Reveal();
                }

                if (w.ToInt32() == 2)
                    Stop();
                if (w.ToInt32() == 3 && prefs == null)
                {
                    Track();
                    Reveal();
                    Talk();
                    if (mic.Active && !hands)
                        push = DateTime.UtcNow;
                }
            }

            return IntPtr.Zero;
        }

        void Track()
        {
            var h = Desktop.GetForegroundWindow();
            if (h != IntPtr.Zero && Desktop.Pid(h) != Desktop.Own && window != h)
            {
                window = h;
                latest = null;
                nextSample = DateTime.MinValue;
            }
        }

        void Reveal()
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
            SetSmall(false);
            if (typing) input.Focus();
        }

        void AskStartup()
        {
            void Decide(bool start)
            {
                o.StartVoice = start;
                o.VoiceSetup = true;
                o.Hands = true;
                var saved = o.Copy();
                saved.Mic = saved.Watch = false;
                Disk.Save("settings.dat", saved);
                consent.Visibility = Visibility.Collapsed;
                ShowText("");
                if (start) { o.Mic = true; Talk(); }
            }
            ShowText("Listen when Lunalo opens? Audio stays on this PC. You can speak over replies or tap the mic to mute.");
            consent.Children.Clear();
            consent.Children.Add(d.Button("Stay muted", "Start muted", () => Decide(false)));
            consent.Children.Add(d.Button("Enable voice", "Listen now and at launch", () => Decide(true), false, true));
            consent.Visibility = Visibility.Visible;
        }

        void ToggleKeyboard()
        {
            typing = !typing;
            composer.Visibility = typing ? Visibility.Visible : Visibility.Collapsed;
            keyboard.Background = typing ? d.Surface : Brushes.Transparent;
            if (typing)
            {
                SetSmall(false);
                Design.Fade(composer);
                input.Focus();
            }
            else Keyboard.ClearFocus();
        }

        void Build()
        {
            engine = new Engine(o, journal);
            d = new Design(o.Light);
            var logo = new Image
            {
                Source = Icon,
                Height = 30,
                Width = 30,
                Margin = new Thickness(0, 0, 9, 0)
            };
            typing = false;
            var name = d.Label("Lunalo", 15);
            name.FontWeight = FontWeights.SemiBold;
            state = d.Label("Muted", 11, d.Muted);
            state.Margin = new Thickness(0, 1, 0, 0);
            screenStatus = d.Label("", 11, d.Muted);
            screenStatus.TextTrimming = TextTrimming.CharacterEllipsis;
            screenStatus.TextWrapping = TextWrapping.NoWrap;
            bars = Enumerable.Range(0, 17).Select(i => new Border
            {
                Background = d.Accent, Width = 2, Height = 3,
                CornerRadius = new CornerRadius(2), Margin = new Thickness(1,0,1,0)
            }).ToArray();
            var levels = Design.Row(bars);
            levels.Height = 30;
            var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 88, Children = { name, state } };
            var left = Design.Row(logo, identity, levels);
            var head = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            keyboard = d.Button("\uE765", "Show or hide keyboard", ToggleKeyboard, true);
            eye = d.Button("\uE7F4", "Window access", ToggleWatch, true);
            talk = d.Button("\uE720", "Voice on or off   Ctrl + Alt + M", Talk, true, true);
            var actions = Design.Row(talk, keyboard, eye, d.Button("\uE71A", "Stop and mute   Ctrl + Alt + X", Stop, true),
                d.Button("\uE713", "Settings", Settings, true), d.Button("\uE921", "Hide to tray", () =>
                {
                    Stop();
                    Hide();
                }, true));
            DockPanel.SetDock(actions, Dock.Right);
            head.Children.Add(actions);
            head.Children.Add(left);
            head.Background = Brushes.Transparent;
            head.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                    SetSmall(!small);
                else if (e.LeftButton == MouseButtonState.Pressed)
                    DragMove();
            };
            detail = d.Label("", 14);
            detail.LineHeight = 22;
            detail.Margin = new Thickness(10, 10, 10, 12);
            answer = new ScrollViewer
            {
                Content = detail,
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Visibility = Visibility.Collapsed
            };
            approval = Design.Row(d.Button("Cancel", "Cancel action", () => review?.TrySetResult(false)), d.Button("Allow once", "Approve this action", () => review?.TrySetResult(true), false, true));
            approval.Visibility = Visibility.Collapsed;
            approval.HorizontalAlignment = HorizontalAlignment.Right;
            approval.Margin = new Thickness(4, 0, 4, 10);
            consent = Design.Row();
            consent.HorizontalAlignment = HorizontalAlignment.Right;
            consent.Visibility = Visibility.Collapsed;
            input = new TextBox
            {
                FontSize = 14,
                Foreground = d.Ink,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = d.Accent,
                MaxLength = 1400,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2, 0, 2, 0)
            };
            var hint = d.Label("Ask Lunalo or type help", 14, d.Muted);
            hint.IsHitTestVisible = false;
            hint.Margin = new Thickness(5, 0, 0, 0);
            input.TextChanged += (s, e) => hint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            input.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Send();
                    e.Handled = true;
                }
            };
            var field = new Grid
            {
                Children =
                {
                    hint,
                    input
                }
            };
            var edit = new DockPanel();
            var buttons = Design.Row(d.Button("\uE74A", "Send", Send, true, true));
            DockPanel.SetDock(buttons, Dock.Right);
            edit.Children.Add(buttons);
            edit.Children.Add(field);
            composer = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = d.Surface,
                CornerRadius = new CornerRadius(23),
                Padding = new Thickness(5, 6, 5, 6),
                Child = edit,
                Margin = new Thickness(0, 9, 0, 0)
            };
            editor = new Grid
            {
                Children =
                {
                    new StackPanel
                    {
                        Children =
                        {
                            answer,
                            approval,
                            screenStatus,
                            consent,
                            composer
                        }
                    }
                }
            };
            var all = new StackPanel
            {
                Children =
                {
                    head,
                    editor
                }
            };
            Content = new Border
            {
                Background = d.Paper,
                BorderBrush = d.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(25),
                Padding = new Thickness(14, 10, 10, 10),
                Child = all
            };
            SetSmall(false);
            WatchStyle();
            SetPhase(Phase.Ready);
        }

        void SetSmall(bool b)
        {
            if (b && (review != null || consent.IsVisible))
                return;
            small = b;
            editor.Visibility = b ? Visibility.Collapsed : Visibility.Visible;
            ((Border)Content).Width = 458;
        }

        void SetPhase(Phase p)
        {
            phase = p;
            state.Text = p == Phase.Ready || p == Phase.Stopped ? (mic.Active ? "Listening" : "Muted") : p.ToString();
            state.Foreground = mic.Active ? d.Accent : d.Muted;
            talk.Foreground = mic.Active ? d.Contrast : d.Ink;
            talk.Background = mic.Active ? d.Accent : d.Surface;
            talk.Content = mic.Active && !hands ? "\uE73E" : "\uE720";
            talk.ToolTip = mic.Active ? (hands ? "Mute microphone" : "Finish speaking") : "Start voice";
            if (p == Phase.Acting)
            {
                approval.Visibility = Visibility.Collapsed;
                review = null;
            }

            if (p == Phase.Listening || p == Phase.Reviewing || p == Phase.Error)
                SetSmall(false);
        }

        void ShowText(string t)
        {
            detail.Text = t;
            answer.Visibility = string.IsNullOrEmpty(t) ? Visibility.Collapsed : Visibility.Visible;
            answer.ScrollToEnd();
        }

        bool Allow(string prompt) => MessageBox.Show(this, prompt, "Lunalo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        void ToggleWatch()
        {
            if (!o.Watch && !Allow("Allow local snapshots of the last active window while Lunalo is visible? Images stay in memory. Exclusions are in Settings."))
                return;
            CancelTurn();
            o.Watch = !o.Watch;
            latest = null;
            nextSample = DateTime.MinValue;
            WatchStyle();
        }

        void WatchStyle()
        {
            eye.Foreground = o.Watch ? d.Accent : d.Muted;
            eye.Background = o.Watch ? d.Surface : Brushes.Transparent;
            screenStatus.Visibility = o.Watch || o.Provider != "Local" ? Visibility.Visible : Visibility.Collapsed;
            screenStatus.Margin = new Thickness(10, 6, 6, 0);
            screenStatus.Text = (o.Provider == "Local" ? "" : o.Provider + " · text only   ") + (o.Watch ? "Window access on" : "");
        }

        void Tick()
        {
            Track();
            if (mark != null && DateTime.Now >= hideMark)
            {
                mark.Close();
                mark = null;
            }

            if (push.HasValue && (GetAsyncKeyState(0x4d) & 0x8000) == 0)
            {
                bool held = (DateTime.UtcNow - push.Value).TotalMilliseconds > 430;
                push = null;
                if (held && mic.Active)
                    Finish();
            }

            if (mic.Active && WindowState == WindowState.Minimized) Stop();
            if (mic.Active)
                try
                {
                    if (mic.Poll(hands))
                        Finish();
                }
                catch (Exception e)
                {
                    Stop();
                    ShowText(e.Message);
                    SetPhase(Phase.Error);
                }

            for (int i = 0; i < bars.Length; i++)
            {
                double envelope = Math.Sin(Math.PI * (i+1) / (bars.Length+1));
                double amplitude = mic.Active && mic.Level > .04 ? 25 * mic.Level : current != null ? 13 : mic.Active ? 5 : 0;
                double wave = .65 + .35 * Math.Sin(Environment.TickCount * .014 + i * .86);
                bars[i].Height = 3 + envelope * amplitude * wave;
                bars[i].Opacity = .28 + envelope * .72;
            }
            if (o.Watch && IsVisible && !small && WindowState != WindowState.Minimized && !observing && window != IntPtr.Zero && DateTime.Now >= nextSample && current == null && prefs == null)
                Observe();
        }

        async void Observe()
        {
            observing = true;
            var h = window;
            var cfg = o.Copy();
            var sw = Stopwatch.StartNew();
            try
            {
                var f = await Task.Run(() => Desktop.Capture(h, cfg));
                if (h != window || !o.Watch)
                    return;
                bool same = f.Same(latest);
                if (!same)
                    latest = f;
                screenStatus.Text = (o.Provider == "Local" ? "" : o.Provider + " · text    ") + "●   " + f.App + "    ·    " + sw.ElapsedMilliseconds + " ms    ·    " + (same ? "unchanged" : "updated");
                nextSample = DateTime.Now.AddMilliseconds(same ? 2400 : 700);
            }
            catch (Exception e)
            {
                latest = null;
                screenStatus.Text = e.Message;
                nextSample = DateTime.Now.AddSeconds(3);
            }
            finally
            {
                observing = false;
            }
        }

        void Stop()
        {
            push = null;
            hands = false;
            mic.Dispose();
            preheat?.Cancel();
            preheat = null;
            CancelTurn();
        }

        void Interrupt()
        {
            if (!hands) return;
            CancelTurn();
            ShowText("");
            SetPhase(Phase.Listening);
        }

        void CancelTurn()
        {
            var c = current;
            current = null;
            review?.TrySetResult(false);
            review = null;
            approval.Visibility = Visibility.Collapsed;
            mark?.Close();
            mark = null;
            if (c != null)
                c.Cancel();
            SetPhase(Phase.Stopped);
        }

        void Talk()
        {
            if (consent.IsVisible) { consent.Visibility = Visibility.Collapsed; ShowText(""); }
            if (mic.Active)
            {
                if (hands) Stop(); else Finish();
                return;
            }

            Stop();
            if (!o.Mic)
            {
                if (!Allow("Enable local microphone input for this session? Tap the mic to mute."))
                    return;
                o.Mic = true;
            }

            hands = o.Hands;
            Listen();
        }

        async void PrepareVoice()
        {
            var session = preheat = new CancellationTokenSource();
            var backend = engine.Models;
            try
            {
                state.Text = "Warming up";
                await Task.Run(() => backend.Start(Role.Omni, session.Token));
            }
            catch (Exception ex)
            {
                if (session == preheat && current == null) ShowText(ex.Message);
            }
            finally
            {
                if (session == preheat)
                {
                    preheat = null;
                    if (current == null && mic.Active) SetPhase(Phase.Listening);
                }
                session.Dispose();
            }
        }

        void Listen()
        {
            try
            {
                mic.Start(o.Input);
                SetPhase(Phase.Listening);
                consent.Visibility = Visibility.Collapsed;
                ShowText(hands ? "" : "Speak, then tap the checkmark to send.");
                if (hands) PrepareVoice();
            }
            catch (Exception e)
            {
                hands = false;
                ShowText(e.Message);
                SetPhase(Phase.Error);
            }
        }

        void Finish()
        {
            byte[] wav;
            try
            {
                wav = mic.Finish(hands);
            }
            catch (Exception e)
            {
                Stop();
                SetPhase(Phase.Error);
                ShowText(e.Message);
                return;
            }

            if (wav == null)
            {
                if (hands) return;
                hands = false;
                SetPhase(Phase.Ready);
                ShowText("No speech detected.");
                return;
            }

            CancelTurn();
            Begin("", wav);
        }

        void Send()
        {
            var text = input.Text.Trim();
            if (text == "")
                return;
            if (hands) { mic.Stream.Reset(); CancelTurn(); } else Stop();
            input.Clear();
            Begin(text, null);
        }

        async void Begin(string text, byte[] wav)
        {
            var c = current = new CancellationTokenSource();
            var ct = c.Token;
            var h = window;
            var worker = engine;
            var config = o.Copy();
            SetSmall(false);
            ShowText("");
            SetPhase(Phase.Routing);
            since.Restart();
            void Post(Action a) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (current == c)
                    a();
            }));
            Action<string> loading = name => Post(() => state.Text = name.Replace("Loading ", "Load "));
            bool done = false;
            try
            {
                await serial.WaitAsync(ct);
                try
                {
                    if (current != c)
                        return;
                    worker.Models.Status += loading;
                    worker.Update = (p, s) => Post(() =>
                    {
                        SetPhase(p);
                        if (s != null)
                            ShowText(s);
                    });
                    worker.Highlight = (rect, label) => Post(() =>
                    {
                        mark?.Close();
                        mark = d.Point(rect, label);
                        hideMark = DateTime.Now.AddSeconds(4);
                    });
                    worker.Confirm = prompt =>
                    {
                        var wait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        ct.Register(() => wait.TrySetResult(false));
                        Post(() =>
                        {
                            review = wait;
                            ShowText(prompt);
                            approval.Visibility = Visibility.Visible;
                            SetPhase(Phase.Reviewing);
                        });
                        return wait.Task;
                    };
                    string result = await Task.Run(() => worker.Run(text, wav, h, ct), ct);
                    if (current != c)
                        return;
                    elapsed = since.Elapsed.TotalMilliseconds;
                    ShowText(result);
                    approval.Visibility = Visibility.Collapsed;
                    lock (journal)
                        journal.Audit(phase + " complete · " + (int)elapsed + " ms");
                    if (config.Speak && (wav != null || config.Neural) && result.Length > 0)
                    {
                        SetPhase(Phase.Speaking);
                        await Task.Run(async () =>
                        {
                            foreach (var part in System.Text.RegularExpressions.Regex.Split(result, @"(?<=[.!?])\s+").Where(x => x.Length > 0))
                            {
                                ct.ThrowIfCancellationRequested();
                                if (config.Neural) await worker.Models.StreamSpeech(part, config.Output, ct);
                                else await Voice.Play(Voice.SystemVoice(part, config.Voice), config.Output, ct);
                            }
                        }, ct);
                    }

                    done = true;
                }
                finally
                {
                    worker.Models.Status -= loading;
                    serial.Release();
                }
            }
            catch (OperationCanceledException)
            {
                if (current == c)
                {
                    SetPhase(Phase.Stopped);
                    ShowText("Cancelled.");
                }
            }
            catch (Exception e)
            {
                if (current == c)
                {
                    ShowText((phase == Phase.Speaking ? detail.Text + "\n" : "") + e.Message);
                    SetPhase(Phase.Error);
                }
            }
            finally
            {
                if (current == c)
                {
                    current = null;
                    review = null;
                    approval.Visibility = Visibility.Collapsed;
                    if (hands && mic.Active) SetPhase(Phase.Listening);
                    else if (done) SetPhase(Phase.Ready);
                }
            }
        }
    }
}
