using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Lunalo
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        public static extern uint RegisterWindowMessage(string name);
        public static readonly uint ShowMessage = RegisterWindowMessage("Lunalo.Desktop.Show.1");
        static void SignalShow()
        {
            foreach (var p in Process.GetProcessesByName("Lunalo"))
            {
                if (p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero)
                    PostMessage(p.MainWindowHandle, ShowMessage, IntPtr.Zero, IntPtr.Zero);
            }

            PostMessage(new IntPtr(0xffff), ShowMessage, IntPtr.Zero, IntPtr.Zero);
        }

        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Disk.Init();
            try
            {
                if (args.Contains("--browser-test"))
                {
                    Task.Run(BrowserChecks.Run).GetAwaiter().GetResult();
                    return 0;
                }
                if (args.Contains("--plans"))
                {
                    Task.Run(Backend.CheckPlans).GetAwaiter().GetResult();
                    return 0;
                }
                if (args.Contains("--voice-test"))
                {
                    Task.Run(VoiceChecks.Run).GetAwaiter().GetResult();
                    return 0;
                }
                if (args.Contains("--fixture"))
                    return Shell.Fixture();
                if (args.Contains("--ui-test"))
                    Disk.Testing = true;
                if (args.Contains("--probe"))
                {
                    Task.Run(Probe).GetAwaiter().GetResult();
                    return 0;
                }

                using var mutex = new Mutex(true, "Local\\LunaloDesktop", out bool first);
                if (!first)
                {
                    if (args.Contains("--ui-test")) throw new InvalidOperationException("Close Lunalo before testing.");
                    SignalShow();
                    return 0;
                }

                var app = new Application();
                return app.Run(new Shell(args));
            }
            catch (Exception e)
            {
                File.WriteAllText(Disk.Cache("startup.log"), e.ToString());
                if (args.Length == 0)
                    MessageBox.Show(e.Message, "Lunalo");
                return 1;
            }
        }

        static async Task Probe()
        {
            using var log = new StreamWriter(Disk.Cache("results.txt"))
            {
                AutoFlush = true
            };
            using var b = new Backend(new Options());
            var ct = CancellationToken.None;
            var pic = File.ReadAllBytes(Disk.Cache("fixture.png"));
            b.Status += s => log.WriteLine(s + "   Free MiB " + Backend.Free());
            async Task Run(string name, Func<Task<string>> fn, int count = 1)
            {
                var list = new List<double>();
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var w = Stopwatch.StartNew();
                        string answer = await fn();
                        w.Stop();
                        list.Add(w.Elapsed.TotalMilliseconds);
                        if (i == 0 || i == count - 1)
                            log.WriteLine($"{name} {w.ElapsedMilliseconds} ms {answer}");
                    }
                    catch (Exception e)
                    {
                        log.WriteLine(e.ToString());
                        break;
                    }
                }

                if (list.Count >= 10)
                {
                    var a = list.Skip(1).OrderBy(x => x).ToArray();
                    log.WriteLine($"{name} warm n={a.Length} p50 {a[(a.Length - 1) / 2]:F1} p95 {a[(int)Math.Ceiling(.95 * a.Length) - 1]:F1}");
                }
            }

            await Run("decision", () => b.Route("What is on my screen?", ct), 21);
            await Run("tools", () => b.Suggest("Launch calculator", ct), 11);
            double[] v = null;
            await Run("embedding", async () =>
            {
                v = await b.Embed("My dog is called Pepper.", false, ct);
                return v.Length.ToString();
            }, 21);
            await Run("recall", async () =>
            {
                var q = await b.Embed("What is my dog's name?", true, ct);
                return Journal.Score(q, v) + " vs " + Journal.Score(q, await b.Embed("Venus orbits the sun.", false, ct));
            });
            await Run("vision", () => b.Chat("What word is on the button?", pic, null, false, null, null, ct), 2);
            await Run("text", () => b.Chat("What is 12 plus 7?", null, null, false, null, null, ct), 21);
            byte[] wav = null;
            await Run("tts", async () =>
            {
                wav = await b.Speak("The sky is blue.", ct);
                return wav.Length.ToString();
            });
            await Run("asr", () => b.Chat("", null, wav, false, null, null, ct));
            await Run("cancel", async () =>
            {
                using var source = new CancellationTokenSource();
                var w = new Stopwatch();
                try
                {
                    await b.Chat("Count to one hundred", null, null, false, null, s =>
                    {
                        if (!w.IsRunning)
                        {
                            w.Start();
                            source.Cancel();
                        }
                    }, source.Token);
                }
                catch (Exception)when (source.IsCancellationRequested)
                {
                    return "canceled in " + w.Elapsed.TotalMilliseconds + " ms";
                }

                return "completed";
            });
            await Run("point", () => b.Chat("Click the red SAVE button.", pic, null, true, null, null, ct), 2);
            log.WriteLine("Free MiB " + Backend.Free());
        }
    }
}
