using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Collections.Generic;

namespace Lunalo
{
    class Frame
    {
        public IntPtr Window;
        public int Pid;
        public Rectangle Bounds;
        public byte[] Image, Sample;
        public DateTime Time;
        public string App;
        public bool Same(Frame f)
        {
            if (f == null || Window != f.Window || Pid != f.Pid || Bounds != f.Bounds)
                return false;
            int count = 0;
            for (int i = 0; i < Sample.Length; i++)
                if (Math.Abs(Sample[i] - f.Sample[i]) > 18)
                    count++;
            return count < Sample.Length / 150;
        }

        public Point Map(int x, int y)
        {
            if (x < 0 || y < 0 || x > 1000 || y > 1000)
                throw new Exception("Point outside the window.");
            return new Point(Bounds.Left + (Bounds.Width - 1) * x / 1000, Bounds.Top + (Bounds.Height - 1) * y / 1000);
        }
    }

    class Target
    {
        public Rectangle Box;
        public AutomationElement Element;
        public string Label;
    }

    interface IMotor
    {
        Task Execute(Frame frame, Target target, string verb, string value, CancellationToken ct);
    }

    partial class Desktop : IMotor
    {
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr h, out Rectangle rect);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")]
        public static extern bool SetWindowDisplayAffinity(IntPtr h, uint flags);
        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")]
        static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr info);
        [DllImport("user32.dll")]
        static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr h, int command);
        public static int Pid(IntPtr h)
        {
            GetWindowThreadProcessId(h, out int p);
            return p;
        }

        public static readonly int Own = Process.GetCurrentProcess().Id;
        public static string Title(IntPtr h)
        {
            var s = new StringBuilder(512);
            GetWindowText(h, s, 512);
            return s.ToString();
        }

        public static Rectangle Bounds(IntPtr h)
        {
            if (!GetWindowRect(h, out var r) || !IsWindowVisible(h) || IsIconic(h))
                throw new Exception("Select a visible window first.");
            return Rectangle.FromLTRB(r.X, r.Y, r.Width, r.Height);
        }

        public static string Check(IntPtr h, Options o)
        {
            if (!o.Watch)
                throw new Exception("Turn on window access first.");
            return CheckControl(h,o);
        }

        public static Frame Inspect(IntPtr h,Options o)
        {
            int id=Pid(h);
            string app=CheckControl(h,o);
            var bounds=Bounds(h);
            if(Pid(h)!=id)throw new Exception("The target changed.");
            return new Frame { Window=h, Pid=id, Bounds=bounds, App=app, Time=DateTime.UtcNow };
        }

        static string CheckControl(IntPtr h,Options o)
        {
            if (h == IntPtr.Zero || Pid(h) == Own)
                throw new Exception("Switch to the app you want me to see, then come back.");
            using var p = Process.GetProcessById(Pid(h));
            string app = p.ProcessName, title = Title(h);
            if (title.Length == 0 || ("credentialuibroker,logonui,consent,lockapp,keepass,bitwarden,1password,password," + o.Exclude).Split(',').Any(w => w.Trim() != "" && (app + " " + title).IndexOf(w.Trim(), StringComparison.OrdinalIgnoreCase) >= 0))
                throw new Exception("Private or excluded window. Access blocked.");
            var focus = AutomationElement.FocusedElement;
            if (focus != null && focus.Current.ProcessId == p.Id && focus.Current.IsPassword)
                throw new Exception("Password field in focus.");
            return app;
        }

        public static Frame Capture(IntPtr h, Options o)
        {
            string app = Check(h, o);
            var r = Bounds(h);
            int id = Pid(h);
            if (r.Width < 16 || r.Height < 16 || (long)r.Width * r.Height > 20000000)
                throw new Exception("Resize the target window.");
            using var raw = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(raw))
            {
                var dc = g.GetHdc();
                try
                {
                    if (!PrintWindow(h, dc, 2))
                        throw new Exception("Windows could not capture this app.");
                }
                finally
                {
                    g.ReleaseHdc(dc);
                }
            }

            if (Bounds(h) != r || Pid(h) != id || Check(h, o) != app)
                throw new Exception("The window changed during capture.");
            var sample = new byte[64 * 36];
            int k = 0;
            for (int j = 0; j < 36; j++)
                for (int i = 0; i < 64; i++)
                {
                    var c = raw.GetPixel((2 * i + 1) * r.Width / 128, (2 * j + 1) * r.Height / 72);
                    sample[k++] = (byte)((c.R + 2 * c.G + c.B) / 4);
                }

            if (sample.Max() < 3)
                throw new Exception("Black frame. This window may be protected.");
            int width = Math.Min(o.Width, r.Width);
            using var preview = new Bitmap(width, Math.Max(1, r.Height * width / r.Width), PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(preview))
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(raw, 0, 0, preview.Width, preview.Height);
            }

            using var ms = new MemoryStream();
            preview.Save(ms, ImageFormat.Png);
            return new Frame
            {
                Window = h,
                Pid = id,
                App = app,
                Bounds = r,
                Sample = sample,
                Image = ms.ToArray(),
                Time = DateTime.UtcNow
            };
        }

        public static Target Find(Frame frame, string label, CancellationToken ct, List<Target> candidates = null)
        {
            var root = AutomationElement.FromHandle(frame.Window);
            var walk = TreeWalker.ControlViewWalker;
            var q = new Queue<AutomationElement>();
            q.Enqueue(root);
            Target partial = null;
            int left = 500;
            var watch = Stopwatch.StartNew();
            while (q.Count > 0 && left > 0 && watch.ElapsedMilliseconds < 1700)
            {
                for (var e = walk.GetFirstChild(q.Dequeue()); e != null && left-- > 0; e = walk.GetNextSibling(e))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        q.Enqueue(e);
                        var name = e.Current.Name;
                        if (string.IsNullOrEmpty(name) || name.Length > 160 || e.Current.IsOffscreen || e.Current.IsPassword)
                            continue;
                        var r = e.Current.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                            continue;
                        var rect = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                        if (!frame.Bounds.Contains(rect))
                            continue;
                        var t = new Target
                        {
                            Box = rect,
                            Element = e,
                            Label = name
                        };
                        var kind = e.Current.ControlType;
                        if (candidates != null && candidates.Count < 96 && e.Current.IsEnabled && (kind == ControlType.Button || kind == ControlType.Hyperlink || kind == ControlType.TabItem || kind == ControlType.TreeItem || kind == ControlType.Edit || kind == ControlType.MenuItem || kind == ControlType.CheckBox || kind == ControlType.ListItem || kind == ControlType.ComboBox))
                            candidates.Add(t);
                        if (name.IndexOf(label, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        if (name.Equals(label, StringComparison.OrdinalIgnoreCase))
                            return t;
                        if (partial == null || name.Length < partial.Label.Length)
                            partial = t;
                    }
                    catch (ElementNotAvailableException)
                    {
                    }
                }
            }

            return partial;
        }

        public static void Verify(Frame f)
        {
            if (Pid(f.Window) != f.Pid || GetForegroundWindow() != f.Window || Bounds(f.Window) != f.Bounds)
                throw new Exception("Target moved or lost focus. Stopped.");
        }

        public static Point Center(Rectangle r) => new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
        static async Task Move(Frame f, Point end, CancellationToken ct)
        {
            var start = Cursor.Position;
            var last = start;
            for (int i = 1; i <= 12; i++)
            {
                ct.ThrowIfCancellationRequested();
                Verify(f);
                var actual = Cursor.Position;
                if (Math.Abs(actual.X - last.X) + Math.Abs(actual.Y - last.Y) > 8 || GetAsyncKeyState(27) < 0)
                    throw new OperationCanceledException();
                double u = i / 12.0;
                u = u * u * (3 - 2 * u);
                last = new Point(start.X + (int)Math.Round(u * (end.X - start.X)), start.Y + (int)Math.Round(u * (end.Y - start.Y)));
                if (!SetCursorPos(last.X, last.Y))
                    throw new Exception("Cursor control denied.");
                await Task.Delay(7, ct);
            }
        }

        static void Guard(Frame f, Point p, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Verify(f);
            if (Cursor.Position != p || !f.Bounds.Contains(p) || GetAncestor(WindowFromPoint(p), 2) != f.Window || new[]
            {
                16,
                17,
                18,
                91,
                92,
                27
            }.Any(key => GetAsyncKeyState(key) < 0))
                throw new Exception("Pointer or keyboard state changed. Stopped.");
            var e = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
            if (e == null || e.Current.IsPassword)
                throw new Exception("Protected control.");
            ct.ThrowIfCancellationRequested();
        }

        static void Mouse(uint flag, int value = 0) => mouse_event(flag, 0, 0, value, UIntPtr.Zero);
        public async Task Execute(Frame f, Target target, string verb, string value, CancellationToken ct)
        {
            Verify(f);
            ct.ThrowIfCancellationRequested();
            if (verb == "maximize" || verb == "minimize" || verb == "restore")
            {
                ShowWindowAsync(f.Window, verb == "maximize" ? 3 : verb == "minimize" ? 6 : 9);
                return;
            }

            if (verb == "type")
            {
                var field = AutomationElement.FocusedElement;
                if (field == null || field.Current.ProcessId != f.Pid || field.Current.IsPassword || !field.TryGetCurrentPattern(ValuePattern.Pattern, out var pat) || ((ValuePattern)pat).Current.IsReadOnly)
                    throw new Exception("Focus a standard editable text field first.");
                Verify(f);
                ct.ThrowIfCancellationRequested();
                ((ValuePattern)pat).SetValue(value);
                if (((ValuePattern)pat).Current.Value != value)
                    throw new Exception("Could not verify text.");
                return;
            }

            var p = Center(target.Box);
            if (target.Element != null)
            {
                var r = target.Element.Current.BoundingRectangle;
                if (r.IsEmpty || !r.Contains(p.X, p.Y) || target.Label != target.Element.Current.Name || target.Element.Current.IsPassword || !target.Element.Current.IsEnabled)
                    throw new Exception("Control changed.");
            }

            await Move(f, p, ct);
            Guard(f, p, ct);
            if (target.Element != null)
            {
                var r = target.Element.Current.BoundingRectangle;
                if (r.IsEmpty || !r.Contains(p.X, p.Y) || target.Label != target.Element.Current.Name || target.Element.Current.IsPassword)
                    throw new Exception("Control moved during pointer travel.");
                var hit = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
                for (int depth = 0; depth < 7 && hit != null && !hit.Equals(target.Element); depth++)
                    hit = TreeWalker.ControlViewWalker.GetParent(hit);
                if (hit == null || !hit.Equals(target.Element))
                    throw new Exception("The intended control is covered.");
            }

            if (verb == "move")
                return;
            if (verb == "scroll")
            {
                Mouse(2048, value == "up" ? 360 : -360);
                return;
            }

            if (verb == "drag")
            {
                var end = Coordinate(f, value);
                Mouse(2);
                try
                {
                    await Move(f, end, ct);
                    Guard(f, end, ct);
                }
                finally
                {
                    Mouse(4);
                }

                return;
            }

            if (verb != "click" && verb != "right click" && verb != "double click")
                throw new Exception("Unsupported action.");
            for (int i = 0; i < (verb == "double click" ? 2 : 1); i++)
            {
                Guard(f, p, ct);
                Mouse(verb == "right click" ? 8u : 2u);
                Mouse(verb == "right click" ? 16u : 4u);
                if (verb == "double click")
                    await Task.Delay(60, ct);
            }
        }

        public static Point Coordinate(Frame f, string text)
        {
            var m = Regex.Match(text, @"^(\d{1,5}),\s*(\d{1,5})$");
            if (!m.Success)
                throw new Exception("Use x,y in window pixels.");
            var p = new Point(f.Bounds.X + int.Parse(m.Groups[1].Value), f.Bounds.Y + int.Parse(m.Groups[2].Value));
            if (!f.Bounds.Contains(p))
                throw new Exception("Point outside window.");
            return p;
        }

        public static bool Minimized(IntPtr h) => IsIconic(h);
        public static async Task<string> Launch(string name, CancellationToken ct)
        {
            string exe = name == "calculator" ? "calc" : name == "paint" ? "mspaint" : name == "notepad" ? "notepad" : throw new Exception("Unknown application.");
            ct.ThrowIfCancellationRequested();
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe + ".exe")) { UseShellExecute = false });
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(125, ct);
                var h = GetForegroundWindow();
                try
                {
                    using var active = Process.GetProcessById(Pid(h));
                    if (active.Id == p.Id || active.ProcessName.StartsWith(exe, StringComparison.OrdinalIgnoreCase) || active.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase))
                        return "Opened " + name + ".";
                }
                catch (ArgumentException)
                {
                }
            }

            return "Launch requested. I couldn't verify the foreground app.";
        }
    }
}
