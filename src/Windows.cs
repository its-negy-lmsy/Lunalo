using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Lunalo
{
    partial class Desktop
    {
        delegate bool WindowVisitor(IntPtr h, IntPtr context);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(WindowVisitor callback, IntPtr context);
        [DllImport("user32.dll")]
        static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr h, int command);
        [DllImport("user32.dll")]
        static extern bool BringWindowToTop(IntPtr h);
        public static string ProcessName(IntPtr h)
        {
            try
            {
                using var p = Process.GetProcessById(Pid(h));
                return p.ProcessName;
            }
            catch (ArgumentException)
            {
                return "";
            }
        }

        public static bool Usable(IntPtr h) => h != IntPtr.Zero && IsWindow(h) && IsWindowVisible(h) && Pid(h) != Own && Title(h).Length > 0 && Title(h) != "Program Manager";
        public static bool Browser(IntPtr h) => Usable(h) && new[]
        {
            "chrome",
            "msedge",
            "firefox",
            "brave",
            "opera",
            "vivaldi",
            "arc",
            "zen",
            "browser"
        }.Contains(ProcessName(h), StringComparer.OrdinalIgnoreCase);
        public static List<IntPtr> Windows()
        {
            var windows = new List<IntPtr>();
            EnumWindows((h, c) =>
            {
                if (Usable(h) && GetWindow(h, 4) == IntPtr.Zero)
                    windows.Add(h);
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        public static async Task Focus(IntPtr h, CancellationToken ct)
        {
            if (!Usable(h))
                throw new Exception("The target window is no longer available.");
            ct.ThrowIfCancellationRequested();
            if (Minimized(h))
                ShowWindowAsync(h, 9);
            if (GetForegroundWindow() != h)
            {
                BringWindowToTop(h);
                SetForegroundWindow(h);
            }

            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(35, ct);
                if (GetForegroundWindow() == h && !Minimized(h))
                    return;
            }

            throw new Exception("Windows kept another app in front. Focus the target and try again.");
        }

        // Only use a real, enabled caption button at the top edge of the intended window.
        static Target Caption(Frame frame, string label, CancellationToken ct)
        {
            try
            {
                var root = AutomationElement.FromHandle(frame.Window);
                var condition = new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.NameProperty, label, PropertyConditionFlags.IgnoreCase));
                var element = root.FindFirst(TreeScope.Descendants, condition);
                ct.ThrowIfCancellationRequested();
                if (element == null || element.Current.IsOffscreen || !element.Current.IsEnabled)
                    return null;
                var rect = element.Current.BoundingRectangle;
                if (rect.IsEmpty || rect.Width < 8 || rect.Width > 140 || rect.Height < 8 || rect.Height > 90)
                    return null;
                var box = new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
                if (!frame.Bounds.Contains(box) || box.Top > frame.Bounds.Top + 48 || box.Right < frame.Bounds.Right - 250)
                    return null;
                return new Target
                {
                    Box = box,
                    Element = element,
                    Label = element.Current.Name
                };
            }
            catch (ElementNotAvailableException)
            {
                return null;
            }
        }

        public static async Task<string> ChangeWindow(IntPtr h, string action, Action<Rectangle, string> highlight, CancellationToken ct, bool showPointer)
        {
            if (!Usable(h))
                throw new Exception("Select a window first.");
            int pid = Pid(h);
            bool Done() => Pid(h) == pid && (action == "minimize" ? Minimized(h) : action == "maximize" ? IsZoomed(h) && !Minimized(h) : !Minimized(h) && !IsZoomed(h));
            if (Done())
                return "Window already " + (action == "minimize" ? "minimized." : action == "maximize" ? "maximized." : "restored.");
            if (Minimized(h))
            {
                ct.ThrowIfCancellationRequested();
                ShowWindowAsync(h, 9);
                for(int i=0; i<25 && Minimized(h); i++) await Task.Delay(20, ct);
                if (action == "restore" && !Minimized(h) && Pid(h) == pid)
                    return "Window restored.";
            }

            await Focus(h, ct);
            var frame = new Frame
            {
                Window = h,
                Pid = pid,
                Bounds = Bounds(h)
            };
            var target = showPointer ? Caption(frame, char.ToUpperInvariant(action[0]) + action.Substring(1), ct) : null;
            if (target != null)
            {
                highlight?.Invoke(target.Box, action);
                await Move(frame, Center(target.Box), ct);
                Guard(frame, Center(target.Box), ct);
            // A page cannot turn a fake caption into a click. Window state uses the HWND.
            }

            if (!Done())
            {
                Verify(frame);
                ct.ThrowIfCancellationRequested();
                ShowWindowAsync(h, action == "maximize" ? 3 : action == "minimize" ? 6 : 9);
            }

            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(55, ct);
                if (Done())
                    return action == "minimize" ? "Window minimized." : action == "maximize" ? "Window maximized." : "Window restored.";
            }

            throw new Exception("Windows did not confirm the requested window state.");
        }
    }
}
