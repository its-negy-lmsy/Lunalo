using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Speech.Synthesis;

namespace Lunalo
{
    partial class Shell
    {
        void Settings()
        {
            if (prefs != null)
            {
                prefs.Activate();
                return;
            }

            Stop();
            var draft = o.Copy();
            var w = prefs = new Window
            {
                Owner = this,
                Title = "Lunalo   ·   Settings",
                Width = 640,
                Height = Math.Min(620, SystemParameters.WorkArea.Height - 50),
                MinWidth = 540,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = d.Paper,
                Foreground = d.Ink,
                FontFamily = FontFamily
            };
            w.SourceInitialized += (s, e) => Design.Protect(w);
            w.Closed += (s, e) =>
            {
                prefs = null;
            };
            var outer = new DockPanel
            {
                Margin = new Thickness(22),
                Background = d.Paper
            };
            var heading = d.Label("Settings", 22);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(5, 0, 0, 22);
            DockPanel.SetDock(heading, Dock.Top);
            outer.Children.Add(heading);
            var nav = new StackPanel
            {
                Width = 142,
                Margin = new Thickness(0, 0, 18, 0)
            };
            var pane = new StackPanel
            {
                Margin = new Thickness(4, 0, 14, 0)
            };
            var scroll = new ScrollViewer
            {
                Content = pane,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var sections = new System.Collections.Generic.List<StackPanel>();
            var buttons = new System.Collections.Generic.List<Button>();
            var status = d.Label("", 12, d.Muted);
            status.MaxWidth = 255;
            var footer = Design.Row(status, d.Button("Cancel", "Discard changes", () => w.Close()), d.Button("Save", "Apply settings", () =>
            {
                if (draft.Provider != "Local" && (!Uri.TryCreate(draft.Url, UriKind.Absolute, out var uri) || !(uri.Scheme == "https" || uri.IsLoopback && uri.Scheme == "http") || draft.Model.Trim() == ""))
                {
                    status.Text = "Enter a base URL and model.";
                    return;
                }

                if (draft.Provider != "Local" && !Allow("Typed chat and its recent turns will go to " + new Uri(draft.Url).Host + ". Voice, screen and saved notes stay local. Continue?"))
                    return;
                if (!serial.Wait(0))
                {
                    status.Text = "Finishing previous task. Try again.";
                    return;
                }

                try
                {
                    lock (journal)
                        journal.Trim(draft.Days);
                    draft.VoiceSetup = true;
                    var saved = draft.Copy();
                    saved.Watch = saved.Mic = false;
                    if (!draft.Hands) saved.StartVoice = draft.StartVoice = false;
                    Disk.Save("settings.dat", saved);
                    engine.Dispose();
                    o = draft;
                    latest = null;
                    w.Close();
                    Build();
                    if (o.Mic && o.Hands) { o.Mic = true; Talk(); }
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
                finally
                {
                    serial.Release();
                }
            }, false, true));
            footer.Margin = new Thickness(0, 16, 0, 0);
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(footer, Dock.Bottom);
            outer.Children.Add(footer);
            outer.Children.Add(nav);
            outer.Children.Add(scroll);
            StackPanel section = null;
            void Section(string name)
            {
                var panel = section = new StackPanel
                {
                    Visibility = Visibility.Collapsed
                };
                pane.Children.Add(panel);
                sections.Add(panel);
                Button button = null;
                button = d.Button(name, name, () =>
                {
                    foreach (var p in sections)
                        p.Visibility = Visibility.Collapsed;
                    foreach (var b in buttons)
                    {
                        b.Background = Brushes.Transparent;
                        b.Foreground = d.Muted;
                    }

                    button.Background = d.Surface;
                    button.Foreground = d.Accent;
                    panel.Visibility = Visibility.Visible;
                    scroll.ScrollToTop();
                });
                buttons.Add(button);
                button.Margin = new Thickness(0, 0, 0, 5);
                nav.Children.Add(button);
                var title = d.Label(name, 18);
                title.FontWeight = FontWeights.SemiBold;
                title.Margin = new Thickness(0, 3, 0, 12);
                panel.Children.Add(title);
            }

            void Info(string text)
            {
                var t = d.Label(text, 13, d.Muted);
                t.Margin = new Thickness(0, 4, 0, 12);
                t.LineHeight = 20;
                section.Children.Add(t);
            }

            void Flag(string text, bool value, Action<bool> apply)
            {
                var check = new CheckBox
                {
                    Foreground = d.Ink,
                    Content = d.Label(text),
                    IsChecked = value,
                    Margin = new Thickness(0, 6, 0, 12),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                check.Click += (s, e) => apply(check.IsChecked == true);
                section.Children.Add(check);
            }

            void Choose(string name, string[] values, int index, Action<int> apply)
            {
                section.Children.Add(d.Label(name, 12, d.Muted));
                var cb = new ComboBox
                {
                    ItemsSource = values,
                    SelectedIndex = Math.Max(0, Math.Min(index, values.Length - 1)),
                    Height = 33,
                    Padding = new Thickness(8, 6, 8, 5),
                    Margin = new Thickness(0, 5, 0, 13)
                };
                cb.SelectionChanged += (s, e) => apply(cb.SelectedIndex);
                section.Children.Add(cb);
            }

            TextBox Field(string name, string value, Action<string> apply)
            {
                section.Children.Add(d.Label(name, 12, d.Muted));
                var box = new TextBox
                {
                    Text = value,
                    Foreground = d.Ink,
                    CaretBrush = d.Accent,
                    Background = d.Surface,
                    BorderBrush = d.Line,
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 5, 0, 12)
                };
                box.TextChanged += (s, e) => apply(box.Text.Trim());
                section.Children.Add(box);
                return box;
            }

            Section("General");
            Flag("Moonlight silver", draft.Light, v => draft.Light = v);
            Info("Ctrl + Alt + Space     Show Lunalo\nCtrl + Alt + M             Tap to toggle or hold to speak\nCtrl + Alt + X              Stop immediately\nEsc                              Stop while focused\n\nDrag the title to move. Double-click to collapse.");
            Info("Type help for examples. Saving resets the current conversation and releases loaded models.");
            Info(hotkeyError);
            Section("Voice");
            Flag("Allow microphone this session", draft.Mic, v => draft.Mic = v);
            Flag("Duplex conversation · interrupt by speaking", draft.Hands, v => draft.Hands = v);
            Flag("Listen on launch · microphone access at startup", draft.StartVoice, v => { draft.StartVoice = v; if (v) draft.Hands = true; });
            Flag("Speak replies to voice input", draft.Speak, v => draft.Speak = v);
            Flag("LFM3 female voice · off uses faster Windows voice", draft.Neural, v => draft.Neural = v);
            Choose("Microphone", Voice.Devices(true), draft.Input + 1, i => draft.Input = i - 1);
            Choose("Speaker", Voice.Devices(false), draft.Output + 1, i => draft.Output = i - 1);
            try
            {
                using var synth = new SpeechSynthesizer();
                var names = new[]
                {
                    "Automatic · female"
                }.Concat(synth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Gender == VoiceGender.Female).Select(v => v.VoiceInfo.Name)).ToArray();
                Choose("Windows voice", names, Array.IndexOf(names, draft.Voice), i => draft.Voice = i == 0 ? "" : names[i]);
            }
            catch (Exception ex)
            {
                Info(ex.Message);
            }

            Info("English transcription. In duplex mode the mic stays active during replies. Speak over Lunalo to interrupt. Use headphones if the speakers trigger the mic.");
            Section("Window & tools");
            Flag("Allow window snapshots this session", draft.Watch, v => draft.Watch = v);
            Flag("Move the pointer to window controls", draft.ShowPointer, v => draft.ShowPointer = v);
            Flag("Use FunctionGemma for app suggestions", draft.UseTools, v => draft.UseTools = v);
            Info("Only the last active window is sampled. Avoid sharing sensitive content. Explicit navigation uses accessible controls without screenshots. Other clicks and typing require approval.");
            Field("Excluded titles or process names, comma separated", draft.Exclude, v => draft.Exclude = v);
            Choose("Maximum image width", new[] { "800", "1024", "1280", "1600" }, Array.IndexOf(new[] { 800, 1024, 1280, 1600 }, draft.Width), i => draft.Width = new[] { 800, 1024, 1280, 1600 }[i]);
            Info("Launch Calculator, Paint or Notepad. Try “click Save”, “move to 80,120”, “scroll down” or “maximize”. No shell or remote MCP access.");
            Section("Models");
            Flag("Use D1 for ambiguous requests when loaded", draft.Router, v => draft.Router = v);
            Choose("GPU layers · Vulkan", new[] { "CPU only", "8", "16", "All when memory permits" }, Array.IndexOf(new[] { 0, 8, 16, 99 }, draft.Layers), i => draft.Layers = new[] { 0, 8, 16, 99 }[i]);
            Choose("Context size", new[] { "4096", "8192" }, draft.Context == 4096 ? 0 : 1, i => draft.Context = i == 0 ? 4096 : 8192);
            foreach (Role r in Enum.GetValues(typeof(Role)))
            {
                section.Children.Add(d.Label(r.ToString()));
                Info(engine.Models.Files.TryGetValue(r, out string file) ? Path.GetFileName(file) : "Not found");
            }

            section.Children.Add(d.Button("Warm up local chat", "Load using saved settings", () =>
            {
                w.Close();
                Warm();
            }));
            Section("Providers");
            Choose("Typed conversation", new[] { "Local", "OpenAI compatible", "Anthropic" }, draft.Provider == "Local" ? 0 : draft.Provider == "Anthropic" ? 2 : 1, i => draft.Provider = new[] { "Local", "OpenAI compatible", "Anthropic" }[i]);
            Field("API base including version, e.g. https://api.openai.com/v1", draft.Url, v => draft.Url = v);
            Field("Model ID", draft.Model, v => draft.Model = v);
            section.Children.Add(d.Label("API key · Windows user encryption", 12, d.Muted));
            var key = new PasswordBox
            {
                Password = draft.Key,
                Background = d.Surface,
                Foreground = d.Ink,
                CaretBrush = d.Accent,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 5, 0, 10)
            };
            key.PasswordChanged += (s, e) => draft.Key = key.Password;
            section.Children.Add(key);
            Info("Use a compatible /v1 base for llama.cpp or BeetleLLM. For Gemini use its OpenAI-compatible base. Anthropic uses /v1/messages. Images and audio always use local models.");
            Section("Memory");
            Flag("Use EmbeddingGemma for note retrieval", draft.Semantic, v => draft.Semantic = v);
            Choose("Keep explicit notes", new[] { "Off · erase notes", "7 days", "30 days", "90 days" }, Array.IndexOf(new[] { 0, 7, 30, 90 }, draft.Days), i => draft.Days = new[] { 0, 7, 30, 90 }[i]);
            Info(journal.Count + " notes. Use “remember …” and “recall …”. Only explicit notes persist. The activity log stores the last 100 status records.");
            section.Children.Add(d.Button("Clear local history and notes", "Delete notes and activity", () =>
            {
                if (Allow("Erase notes, activity and conversation?"))
                {
                    lock (journal)
                        journal.Clear();
                    engine.Reset();
                    ShowText("");
                    w.Close();
                }
            }));
            Section("Diagnostics");
            var stats = d.Label("", 13, d.Muted);
            stats.LineHeight = 22;
            section.Children.Add(stats);
            async void Refresh()
            {
                var available = await Task.Run(() => Backend.Free());
                stats.Text = "Resident   " + (engine.Models.Residents == "" ? "None" : engine.Models.Residents) + "\nGPU free   " + (available < 0 ? "Unavailable" : available + " MiB") + "\nDesktop process   " + Process.GetCurrentProcess().WorkingSet64 / 1048576 + " MiB\nLast request   " + (elapsed > 0 ? elapsed.ToString("F0") + " ms" : "None") + "\n";
            }

            Refresh();
            section.Children.Add(d.Button("Refresh readings", "Update diagnostics", Refresh));
            Info("\nRecent activity\n" + string.Join("\n", journal.History));
            buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.Content = outer;
            w.Show();
        }

        async void Warm()
        {
            Stop();
            var c = current = new CancellationTokenSource();
            var b = engine.Models;
            try
            {
                SetPhase(Phase.Thinking);
                ShowText("Loading local chat…");
                await Task.Run(async () =>
                {
                    await b.Start(Role.Omni, c.Token);
                    if (o.Router)
                        await b.Start(Role.Decision, c.Token);
                });
                if (current == c)
                {
                    SetPhase(Phase.Ready);
                    ShowText("Loaded " + b.Residents + ".");
                }
            }
            catch (Exception ex)
            {
                if (current == c)
                {
                    ShowText(ex.Message);
                    SetPhase(Phase.Error);
                }
            }
            finally
            {
                if (current == c)
                    current = null;
            }
        }
    }
}
