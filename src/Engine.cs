using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;

namespace Lunalo
{
    class Engine : IDisposable
    {
        public readonly Backend Models;
        readonly Options o;
        readonly Journal journal;
        readonly IMotor motor = new Desktop();
        readonly List<object> turns = new List<object>();
        public Action<Phase, string> Update;
        internal const string YouTube = "https://www.youtube.com/";
        internal Action<string> OpenSite = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        internal static bool IsYouTube(string request) => Regex.IsMatch(request.Trim(),
            @"^(?:(?:hey\s+)?lunalo[,\s]+)?(?:(?:can|could|would) you )?(?:please )?(?:open(?: up)?|launch|start|go to|take me to|bring up) (?:the )?you\s*[- ]?tube(?:\.com)?(?: (?:website|app))?(?: for me)?(?:[ ,]+please)?[.!?]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        void Audit(string description)
        {
            lock (journal)
                journal.Audit(description);
        }

        public Action<Rectangle, string> Highlight;
        public Func<string, Task<bool>> Confirm;
        public Engine(Options options, Journal j)
        {
            o = options;
            journal = j;
            Models = new Backend(o);
        }

        public void Dispose() => Models.Dispose();
        public void Reset()
        {
            lock (turns)
                turns.Clear();
        }

        void RequireControl()
        {
            if (!o.Control)
                throw new Exception("Desktop actions are off. Enable them in Settings.");
        }

        async Task Review(string prompt, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            RequireControl();
            Update(Phase.Reviewing, prompt);
            if (!await Confirm(prompt))
            {
                Audit("Action declined");
                throw new OperationCanceledException();
            }

            ct.ThrowIfCancellationRequested();
        }

        public async Task<string> Run(string text, byte[] speech, IntPtr window, CancellationToken ct)
        {
            // Only explicit typed steps can form a workflow. Never parse instructions from model output.
            if (speech == null && !text.StartsWith("remember ", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("type ", StringComparison.OrdinalIgnoreCase) && text.Contains(" then "))
            {
                var steps = text.Split(new[] { " then " }, StringSplitOptions.None);
                if (steps.All(s => Regex.IsMatch(s, @"^(?:open|launch|start|type|click|move to|scroll|point to|minimize|maximize|restore)\b", RegexOptions.IgnoreCase)))
                {
                    if (steps.Length > 4 || steps.Distinct(StringComparer.OrdinalIgnoreCase).Count() != steps.Length)
                        throw new Exception("Use up to four distinct steps.");
                    RequireControl();
                    var results = new List<string>();
                    foreach (var step in steps)
                    {
                        ct.ThrowIfCancellationRequested();
                        var outcome = await Single(step, null, window, ct);
                        results.Add(outcome);
                        if (!Regex.IsMatch(outcome, @"^(Opened |Text verified|Pointer position verified|Control changed|Highlighted |Window state verified)"))
                            break;
                        window = Desktop.GetForegroundWindow();
                        if (Desktop.Pid(window) == Desktop.Own)
                            break;
                    }

                    return string.Join("\n", results);
                }
            }

            return await Single(text, speech, window, ct);
        }

        async Task<string> Single(string text, byte[] speech, IntPtr window, CancellationToken ct)
        {
            if (speech != null)
            {
                Update(Phase.Transcribing, null);
                text = (await Models.Chat("", null, speech, false, null, null, ct)).Trim().TrimEnd('.');
                if (text == "")
                    throw new Exception("No speech detected.");
                Update(Phase.Routing, "You said   " + text);
            }

            ct.ThrowIfCancellationRequested();
            string lower = text.ToLowerInvariant().TrimEnd('.', '?', '!');
            if (IsYouTube(text))
            {
                Update(Phase.Acting, null);
                ct.ThrowIfCancellationRequested();
                OpenSite(YouTube);
                Audit("Requested YouTube in default browser");
                return "Opening YouTube.";
            }
            if (lower == "help")
                return "Try “Open YouTube”, “What’s on my screen?”, “Where is Save?”, “open calculator”, “remember my dog is Pepper” or “recall dog”. Window access and actions are opt-in.";
            if (lower == "time" || lower == "what time is it")
                return DateTime.Now.ToString("h:mm tt • dddd, d MMMM");
            if (lower == "stop" || lower == "cancel")
                throw new OperationCanceledException();
            if (lower.StartsWith("remember "))
            {
                if (o.Days == 0)
                    throw new Exception("Memory retention is off.");
                string note = text.Substring(9).Trim();
                if (note.Length == 0 || note.Length > 600)
                    throw new Exception("Use a note between 1 and 600 characters.");
                var vector = o.Semantic ? await Models.Embed(note, false, ct) : null;
                ct.ThrowIfCancellationRequested();
                lock (journal)
                {
                    ct.ThrowIfCancellationRequested();
                    journal.Store(note, vector);
                }

                return "Saved locally for up to " + o.Days + " days.";
            }

            bool recall = lower == "recall" || lower.StartsWith("recall ");
            var open = Regex.Match(lower, @"^(?:please )?(?:open|launch|start)(?: the)? (notepad|calculator|paint)$");
            var cmd = Regex.Match(text.TrimEnd('?'), @"^(?:please )?(where is|where's|point to|find|show me|right click|double click|click|move to|scroll|drag|type|maximize|minimize|restore)(?: (.+))?$", RegexOptions.IgnoreCase);
            if (cmd.Success && (o.Watch || !Regex.IsMatch(cmd.Groups[1].Value, @"^(where is|where's|find|show me)$", RegexOptions.IgnoreCase)))
            {
                string verb = cmd.Groups[1].Value.ToLowerInvariant();
                string arg = cmd.Groups[2].Value.Trim();
                bool point = new[]
                {
                    "where is",
                    "where's",
                    "point to",
                    "find",
                    "show me"
                }.Contains(verb);
                if (!point)
                    RequireControl();
                if (verb == "move to")
                    verb = "move";
                if (verb == "scroll" && arg != "up" && arg != "down")
                    throw new Exception("Use scroll up or scroll down.");
                if (verb == "type" && (arg.Length == 0 || arg.Length > 250))
                    throw new Exception("Use type followed by up to 250 characters.");
                Update(Phase.Reading, null);
                var frame = Desktop.Capture(window, o);
                Target target = null;
                if (verb != "type" && verb != "maximize" && verb != "restore" && verb != "minimize")
                {
                    string label = Regex.Replace(arg, @"^the | button$", "", RegexOptions.IgnoreCase);
                    if (verb == "scroll")
                        target = new Target
                        {
                            Box = frame.Bounds
                        };
                    else if (verb == "drag" || Regex.IsMatch(arg, @"^\d+,\s*\d+$"))
                    {
                        var coords = arg.Split(new[] { " to " }, StringSplitOptions.None);
                        if (verb == "drag" && coords.Length != 2)
                            throw new Exception("Use drag x,y to x,y.");
                        var p = Desktop.Coordinate(frame, coords[0]);
                        target = new Target
                        {
                            Box = new Rectangle(p.X - 12, p.Y - 12, 24, 24)
                        };
                        if (verb == "drag")
                        {
                            arg = coords[1];
                            Desktop.Coordinate(frame, arg);
                        }
                    }
                    else
                    {
                        if (label.Length == 0)
                            throw new Exception("Name the control to locate.");
                        target = Desktop.Find(frame, label, ct);
                        if (target == null)
                        {
                            if (!point)
                                throw new Exception("No matching accessible control. Try “point to " + label + "” for a visual estimate.");
                            var response = await Models.Chat("Click the " + label + ".", frame.Image, null, true, null, null, ct);
                            var m = Regex.Match(response, @"[\[(]\s*(\d{1,4})\s*,\s*(\d{1,4})\s*[\])]");
                            if (!m.Success)
                                throw new Exception("No reliable point found.");
                            if (!frame.Same(Desktop.Capture(window, o)))
                                throw new Exception("The window changed. Please try again.");
                            var p = frame.Map(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
                            ct.ThrowIfCancellationRequested();
                            Highlight(new Rectangle(p.X - 24, p.Y - 24, 48, 48), "Estimate");
                            return "Visual estimate only. Check the highlighted area.";
                        }
                    }

                    ct.ThrowIfCancellationRequested();
                    Highlight(target.Box, point ? "Here" : verb);
                    if (point)
                        return "Highlighted " + (target.Label ?? label) + " in " + frame.App + ".";
                }

                await Review(frame.App + "   ·   " + (verb == "type" ? "Replace focused field with “" + arg + "”" : text) + (target?.Label != null ? " → " + target.Label : ""), ct);
                Update(Phase.Acting, null);
                Desktop.SetForegroundWindow(window);
                await Task.Delay(220, ct);
                Desktop.Verify(frame);
                var fresh = Desktop.Capture(window, o);
                if (!frame.Same(fresh))
                    throw new Exception("The window changed since review. Action cancelled.");
                Audit("Approved " + verb + " in " + fresh.App);
                await motor.Execute(fresh, target, verb, arg, ct);
                await Task.Delay(280, ct);
                if (verb == "type")
                    return "Text verified.";
                if (target?.Element != null)
                {
                    try
                    {
                        string changed = target.Element.Current.Name;
                        if (changed != target.Label)
                            return "Control changed to " + changed + ".";
                    }
                    catch (System.Windows.Automation.ElementNotAvailableException)
                    {
                        return "Control closed. Check the result.";
                    }
                }

                if (verb == "maximize" && Desktop.IsZoomed(window) || verb == "restore" && !Desktop.IsZoomed(window) && !Desktop.Minimized(window))
                    return "Window state verified.";
                if (verb == "move")
                    return "Pointer position verified.";
                if (verb == "minimize" && Desktop.Minimized(window))
                    return "Window minimized.";
                if (Desktop.GetForegroundWindow() != window)
                    return "Focus changed after the action. Check the result.";
                return fresh.Same(Desktop.Capture(window, o)) ? "Action sent. No visible change detected." : "Action sent. The window changed.";
            }

            bool screen = Regex.IsMatch(lower, @"\b(on (my|the) screen|this window|my screen|screen|what do you see|what am i looking at)\b");
            bool tool = open.Success || Regex.IsMatch(lower, @"^(please )?(launch|start|open) ");
            if (!tool && !screen && !recall && speech == null && o.Router && Models.Files.ContainsKey(Role.Decision) && text.Length < 500)
            {
                Update(Phase.Routing, null);
                string route = await Models.Route(text, ct);
                screen = route == "screen" && o.Watch;
                tool = route == "tool" && o.Control && o.UseTools;
                recall = route == "memory" && journal.Count > 0;
            }

            if (tool)
            {
                RequireControl();
                string name = open.Success ? open.Groups[1].Value : o.UseTools ? await Models.Suggest(text, ct) : "";
                if (name == "")
                    return "I can launch Calculator, Notepad or Paint. Which one?";
                await Review("Open " + name + "?", ct);
                Update(Phase.Acting, null);
                Audit("Approved launch " + name);
                return await Desktop.Launch(name, ct);
            }

            if (recall)
            {
                string query = Regex.Replace(text, @"^recall\s*", "", RegexOptions.IgnoreCase);
                if (o.Days == 0 || journal.Count == 0)
                    return "There are no saved notes.";
                var q = o.Semantic && query != "" ? await Models.Embed(query, true, ct) : null;
                lock (journal)
                {
                    journal.Trim(o.Days);
                    var hit = journal.Find(query, q);
                    return hit == "" ? "No matching note." : hit;
                }
            }

            byte[] image = null;
            if (screen)
            {
                Update(Phase.Reading, null);
                image = Desktop.Capture(window, o).Image;
            }

            Update(Phase.Thinking, null);
            List<object> previous = null;
            if (!screen && (speech == null || o.Provider == "Local"))
                lock (turns)
                    previous = turns.ToList();
            string answer = await Models.Chat(text, image, null, false, previous, s => Update(Phase.Thinking, s), ct, speech != null);
            ct.ThrowIfCancellationRequested();
            if (!screen && (speech == null || o.Provider == "Local"))
                lock (turns)
                {
                    ct.ThrowIfCancellationRequested();
                    turns.Add(new { role = "user", content = text });
                    turns.Add(new { role = "assistant", content = answer });
                    while (turns.Count > 6)
                        turns.RemoveRange(0, 2);
                }

            return answer;
        }
    }
}
