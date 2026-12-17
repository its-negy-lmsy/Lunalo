using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Lunalo
{
    static class BrowserChecks
    {
        public static async Task Run()
        {
            Disk.Testing = true;
            using var log = new StreamWriter(Disk.Cache("browser-test.txt"))
            {
                AutoFlush = true
            };
            var ct = CancellationToken.None;
            var token = "Lunalo" + Guid.NewGuid().ToString("N").Substring(0, 10);
            string file = Disk.Cache("fixture.html");
            File.WriteAllText(file, "<title>" + token + "</title><button style='margin:120px;font:30px Arial' onclick=\"document.title='" + token + "Verified';this.innerText='Saved'\">Save</button>");
            var chrome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google/Chrome/Application/chrome.exe");
            var config = new Options
            {
                Watch = true,
                Router = false
            };
            using var engine = new Engine(config, new Journal());
            IntPtr h = IntPtr.Zero;
            int pid = 0;
            engine.Update = (p, s) => log.WriteLine(p + " " + s);
            engine.Highlight = (rect, label) => log.WriteLine("Target " + label + " " + rect);
            engine.Confirm = s => Task.FromResult(Desktop.Pid(h) == pid && Desktop.Title(h).StartsWith(token) && s.Contains("Save"));
            engine.OpenSite = async (url, c) =>
            {
                if (new Uri(url).Host.Replace("www.", "") != "youtube.com")
                    throw new Exception("Unexpected domain " + url);
                var args = "--no-first-run --no-default-browser-check --disable-background-networking --disable-sync --disable-extensions --force-renderer-accessibility --window-size=860,540 --window-position=80,80 --user-data-dir=\"" + Disk.Cache("browser-check") + "\" \"" + new Uri(file).AbsoluteUri + "\"";
                using var p = Process.Start(new ProcessStartInfo(chrome, args) { UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                for (int i = 0; i < 100; i++)
                {
                    await Task.Delay(120, c);
                    h = Desktop.Windows().FirstOrDefault(x => Desktop.Title(x).StartsWith(token) && Desktop.Browser(x));
                    if (h != IntPtr.Zero)
                    {
                        pid = Desktop.Pid(h);
                        await Desktop.Focus(h, c);
                        return h;
                    }
                }

                throw new Exception("Isolated browser did not appear");
            };
            try
            {
                log.WriteLine(await engine.Run("", Voice.SystemVoice("Open YouTube.", ""), IntPtr.Zero, ct));
                await Task.Delay(600);
                if (h == IntPtr.Zero)
                    throw new Exception("Missing browser");
                log.WriteLine(await engine.Run("", Voice.SystemVoice("Minimize the tab.", ""), IntPtr.Zero, ct));
                if (!Desktop.Minimized(h))
                    throw new Exception("Not minimized");
                log.WriteLine(await engine.Run("restore it", null, IntPtr.Zero, ct));
                if (Desktop.Minimized(h))
                    throw new Exception("Not restored");
                await Task.Delay(350);
                var before = Cursor.Position;
                log.WriteLine(await engine.Run("click Save", null, h, ct));
                log.WriteLine("Pointer travel " + (Cursor.Position != before));
                if (!Desktop.Title(h).StartsWith(token + "Verified"))
                    throw new Exception("Button not activated");
                log.WriteLine("PASS");
            }
            finally
            {
                if (h != IntPtr.Zero && Desktop.Pid(h) == pid && Desktop.Title(h).StartsWith(token))
                    ((System.Windows.Automation.WindowPattern)System.Windows.Automation.AutomationElement.FromHandle(h).GetCurrentPattern(System.Windows.Automation.WindowPattern.Pattern)).Close();
            }
        }
    }
}
