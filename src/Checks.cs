using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace Lunalo
{
    partial class Shell
    {
        public static int Fixture()
        {
            var button = new Button
            {
                Content = "Save",
                Width = 130,
                Height = 50,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var sample = new Window
            {
                Content = button,
                Width = 510,
                Height = 300,
                Title = "Lunalo fixture",
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            button.Click += (s, e) =>
            {
                button.Content = "Saved";
                sample.Title = "Verified";
            };
            sample.Loaded += async (s, e) =>
            {
                sample.Show();
                sample.Activate();
                await Task.Delay(20000);
                sample.Close();
            };
            return new Application().Run(sample);
        }

        static void Snapshot(Window w, string name)
        {
            w.UpdateLayout();
            var v = (FrameworkElement)w.Content;
            var b = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var rect = new Rect(0, 0, v.ActualWidth, v.ActualHeight);
                dc.DrawRectangle(w.Background, null, rect);
                dc.DrawRectangle(new VisualBrush(v), null, rect);
            }

            b.Render(visual);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(b));
            using var f = File.Create(Disk.Cache(name + ".png"));
            enc.Save(f);
        }

        async Task UiTest()
        {
            using var log = new StreamWriter(Disk.Cache("ui-test.txt"))
            {
                AutoFlush = true
            };
            try
            {
                await Task.Delay(350);
                Snapshot(this, "bar");
                log.WriteLine("Rendered bar");
                ToggleKeyboard();
                await Task.Delay(250);
                Snapshot(this, "keyboard");
                ToggleKeyboard();
                AskStartup();
                await Task.Delay(250);
                Snapshot(this, "consent");
                consent.Visibility = Visibility.Collapsed;
                Settings();
                await Task.Delay(400);
                Snapshot(prefs, "prefs");
                prefs.Close();
                log.WriteLine("Settings");
                o.Speak = false;
                o.Semantic = false;
                input.Text = "help";
                Send();
                await Task.Delay(450);
                Snapshot(this, "help");
                log.WriteLine(detail.Text);
                var negative = new Frame
                {
                    Bounds = new System.Drawing.Rectangle(-1920, -300, 1920, 1080)
                };
                if (negative.Map(1000, 1000).X != -1 || negative.Map(0, 0).Y != -300)
                    throw new Exception("Coordinates");
                log.WriteLine("Negative coordinate mapping OK");
                log.WriteLine("Devices " + Voice.Devices(true).Length + " / " + Voice.Devices(false).Length);
                var wav = await Task.Run(() => Voice.SystemVoice("Test", ""));
                log.WriteLine("System voice " + wav.Length);
                using var sample = Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, "--fixture") { UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                await Task.Delay(1400);
                sample.Refresh();
                var h = sample.MainWindowHandle;
                if (h == IntPtr.Zero || Desktop.Pid(h) != sample.Id)
                    throw new Exception("Fixture missing");
                Desktop.SetForegroundWindow(h);
                await Task.Delay(250);
                var opts = new Options
                {
                    Watch = true
                };
                var f = await Task.Run(() => Desktop.Capture(h, opts));
                File.WriteAllBytes(Disk.Cache("window.png"), f.Image);
                var times = await Task.Run(() => Enumerable.Range(0, 20).Select(i =>
                {
                    var sw = Stopwatch.StartNew();
                    var fresh = Desktop.Capture(h, opts);
                    if (!fresh.Same(f))
                        throw new Exception("Duplicate mismatch");
                    return sw.Elapsed.TotalMilliseconds;
                }).OrderBy(x => x).ToArray());
                log.WriteLine("Capture p50 " + times[9] + " p95 " + times[18]);
                opts.Exclude = "fixture";
                try
                {
                    await Task.Run(() => Desktop.Capture(h, opts));
                    throw new Exception("Exclusion failed");
                }
                catch (Exception e)when (e.Message.Contains("excluded"))
                {
                    log.WriteLine("Exclusion OK");
                }

                o.Watch = true;
                o.Control = true;
                window = h;
                Activate();
                await Task.Delay(250);
                async Task WaitUntil(Func<bool> condition)
                {
                    for (int i = 0; i < 180; i++)
                    {
                        if (condition())
                            return;
                        await Task.Delay(50);
                    }

                    throw new Exception("Timed out: " + detail.Text);
                }

                input.Text = "remember my dog is Pepper";
                Send();
                await WaitUntil(() => current == null);
                if (!new Journal().Find("dog", null).Contains("Pepper"))
                    throw new Exception("No persistent recall");
                log.WriteLine("Encrypted note reload OK");
                journal.Clear();
                input.Text = "click Save";
                Send();
                await WaitUntil(() => review != null);
                Stop();
                await Task.Delay(200);
                if (Desktop.Title(h) == "Verified")
                    throw new Exception("Stop failed");
                log.WriteLine("Review cancelled");
                input.Text = "click Save";
                Send();
                await WaitUntil(() => review != null);
                await Task.Delay(300);
                Snapshot(this, "review");
                review.TrySetResult(true);
                await WaitUntil(() => current == null);
                log.WriteLine("Approved through shell: " + detail.Text);
                if (Desktop.Title(h) != "Verified")
                    throw new Exception("Reviewed action failed");
                var target = await Task.Run(() => Desktop.Find(f, "Saved", CancellationToken.None));
                if (target == null)
                    throw new Exception("No control");
                log.WriteLine("UI Automation found " + target.Label);
                mark = d.Point(target.Box, "Here");
                await Task.Delay(250);
                Snapshot(mark, "mark");
                mark.Close();
                mark = null;
                log.WriteLine("Verified label change");
                if (Desktop.Title(h) != "Verified")
                    throw new Exception("No invocation");
                log.WriteLine("Fixture invoked and verified");
                sample.CloseMainWindow();
                log.WriteLine("PASS");
            }
            catch (Exception ex)
            {
                log.WriteLine(ex);
            }
            finally
            {
                Application.Current.Shutdown();
            }
        }
    }
}
