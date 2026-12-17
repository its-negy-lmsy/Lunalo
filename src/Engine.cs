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
    partial class Engine : IDisposable
    {
        public readonly Backend Models;
        readonly Options o;
        readonly Journal journal;
        readonly IMotor motor = new Desktop();
        readonly List<object> turns = new List<object>();
        public Action<Phase, string> Update;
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

        async Task Review(string prompt, CancellationToken ct)
        {
            await Permit(prompt, ct);
        }

        public async Task<string> Run(string text, byte[] speech, IntPtr window, CancellationToken ct)
        {
            return await Single(text, speech, window, ct);
        }

        async Task<string> Single(string text, byte[] speech, IntPtr window, CancellationToken ct, bool planned = false)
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
            bool screen = Regex.IsMatch(lower, @"\b(on (my|the) screen|this window|my screen|screen|what do you see|what am i looking at)\b");
            bool literal = Regex.IsMatch(lower, @"^(type |drag |scroll (up|down)$|(?:move to|click|point to|double click|right click) \d+,\s*\d+$|where is |where's |find |show me |point to )");
            bool command = DirectRequest(text);
            bool advisory = Regex.IsMatch(lower, @"\b(don't|dont|do not|never|without|instead of|how do|how can|how to|explain|describe|what if|tell me how)\b");
            if (!planned && !literal && !recall && lower != "help")
            {
                if (!advisory && !command && !screen && o.Router && Models.Residents.Contains("Decision") && text.Length < 500 && Models.Files.ContainsKey(Role.Decision) && !Regex.IsMatch(lower, @"^(how |what |who |when |why |explain |tell me |don't |do not |never )"))
                {
                    string route = await Models.Route(text, ct);
                    command = route == "tool";
                    screen = route == "screen" && o.Watch;
                    recall = route == "memory" && journal.Count > 0;
                }

                if (command)
                {
                    var navigation=Regex.Match(text,@"^(?:please )?(?:navigate to|switch to|go to|open|select|show me) (?:the )?(.+?) (?:tab|section|panel|page|view)[.!?]*$",RegexOptions.IgnoreCase);
                    if(navigation.Success && Desktop.Usable(window) && !Regex.IsMatch(text,@"\b(and|then|after|before)\b",RegexOptions.IgnoreCase))
                        return await Navigate(window,navigation.Groups[1].Value,ct);
                    string result = await Computer(text, window, ct);
                    if (result != null)
                        return result;
                }
            }

            var cmd = Regex.Match(text.TrimEnd('?'), @"^(?:please )?(where is|where's|point to|find|show me|right click|double click|click|move to|scroll|drag|type|maximize|minimize|restore)(?: (.+))?$", RegexOptions.IgnoreCase);
            if ((planned || literal) && cmd.Success && (o.Watch || !Regex.IsMatch(cmd.Groups[1].Value, @"^(where is|where's|find|show me)$", RegexOptions.IgnoreCase)))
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
                bool pixels = verb=="drag" || Regex.IsMatch(arg,@"^\d+,\s*\d+$");
                if (pixels && !o.Watch)
                    await Permit("Use a local snapshot for this pixel target?", ct);

                var access = o.Copy();
                access.Watch = true;
                if (verb == "move to")
                    verb = "move";
                if (verb == "scroll" && arg != "up" && arg != "down")
                    throw new Exception("Use scroll up or scroll down.");
                if (verb == "type" && (arg.Length == 0 || arg.Length > 250))
                    throw new Exception("Use type followed by up to 250 characters.");
                Update(Phase.Reading, null);
                var frame = pixels ? Desktop.Capture(window, access) : Desktop.Inspect(window,access);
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
                        var choices = new List<Target>();
                        target = Desktop.Find(frame, label, ct, choices);
                        if (target == null)
                        {
                            Update(Phase.Reading, "Matching visible controls…");
                            target = await Models.MatchControl(label, choices, ct);
                        }

                        if (target == null)
                        {
                            if (!point)
                                throw new Exception("No matching accessible control. Try “point to " + label + "” for a visual estimate.");
                            if (!o.Watch) await Permit("Use a local screenshot to estimate the target?",ct);
                            frame=Desktop.Capture(window,access);
                            var response = await Models.Chat("Click the " + label + ".", frame.Image, null, true, null, null, ct);
                            var m = Regex.Match(response, @"[\[(]\s*(\d{1,4})\s*,\s*(\d{1,4})\s*[\])]");
                            if (!m.Success)
                                throw new Exception("No reliable point found.");
                            if (!frame.Same(Desktop.Capture(window, access)))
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

                if (pixels || (verb!="move" && verb!="scroll" && !SafeNavigation(verb,target)))
                    await Review(frame.App + "   ·   " + (verb == "type" ? "Replace focused field with “" + arg + "”" : text) + (target?.Label != null ? " → " + target.Label : ""), ct);
                Update(Phase.Acting, null);
                await Desktop.Focus(window, ct);
                Desktop.Verify(frame);
                var fresh = pixels ? Desktop.Capture(window, access) : Desktop.Inspect(window, access);
                if (frame.Bounds != fresh.Bounds || frame.Pid != fresh.Pid || (pixels && !frame.Same(fresh)))
                    throw new Exception("The window changed since review. Action cancelled.");
                Audit("Dispatch " + verb + " in " + fresh.App);
                await motor.Execute(fresh, target, verb, arg, ct);
                if (verb=="move") return "Pointer position verified.";
                if (verb=="scroll") return "Scroll input sent.";
                await Task.Delay(90, ct);
                if (verb == "type")
                    return "Text verified.";
                if (target?.Element != null)
                {
                    var focused = System.Windows.Automation.AutomationElement.FocusedElement;
                    if (verb == "click" && focused != null && focused.Equals(target.Element) && focused.Current.ControlType == System.Windows.Automation.ControlType.Edit)
                        return "Focused " + target.Label + ".";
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
                if (!pixels) return "Input sent. No state change verified.";
                return fresh.Same(Desktop.Capture(window, access)) ? "Action sent. No visible change detected." : "Action sent. The window changed.";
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
