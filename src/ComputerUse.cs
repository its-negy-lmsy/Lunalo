using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Lunalo
{
    partial class Engine
    {
        IntPtr lastWindow;
        int lastPid;
        string prior = "none";
        internal Func<string, CancellationToken, Task<IntPtr>> OpenSite = LaunchWebsite;
        static async Task<IntPtr> LaunchWebsite(string url, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            for (int i = 0; i < 55; i++)
            {
                await Task.Delay(100, ct);
                var h = Desktop.GetForegroundWindow();
                if (Desktop.Browser(h) && !Desktop.Minimized(h))
                    return h;
            }

            return IntPtr.Zero;
        }

        void RememberWindow(IntPtr h, string action)
        {
            lastWindow = h;
            lastPid = Desktop.Pid(h);
            prior = action + (Desktop.Browser(h) ? " in browser" : " in application");
        }

        internal static bool DirectRequest(string request)
        {
            if (Regex.IsMatch(request, @"\b(don't|dont|do not|not|never|without|instead of|how do|how can|how to|explain|describe|what if|why|tell me how)\b", RegexOptions.IgnoreCase))
                return false;
            return Regex.IsMatch(request, @"^(?:(?:hey|lunalo|please|now|then|and|okay|ok|just|can you|could you|will you|would you|i want you to|i need you to|go ahead and)[,\s]+)*(?:open|go to|visit|navigate|launch|start|take me|bring|switch|select|click|double.click|right.click|press|tap|hit|hover|move|drag|type|point|scroll|minimi[sz]e|maximi[sz]e|restore|hide|shrink|expand|make|put|show|focus|pick|use|fill|return)\b", RegexOptions.IgnoreCase);
        }

        internal static string Website(string domain)
        {
            string host = domain.Trim().ToLowerInvariant();
            if (host.StartsWith("https://"))
                host = host.Substring(8);
            host = host.TrimEnd('/');
            if (host.Length > 150 || !Regex.IsMatch(host, @"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,20}$") || host.Contains("xn--") || Regex.IsMatch(host, @"\.(local|internal|localhost|invalid|test)$"))
                throw new Exception("Please specify the site's public domain.");
            return "https://" + host + "/";
        }

        async Task Permit(string prompt, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Update(Phase.Reviewing, prompt);
            if (Confirm == null || !await Confirm(prompt))
                throw new OperationCanceledException();
            ct.ThrowIfCancellationRequested();
        }

        async Task<string> Computer(string request, IntPtr window, CancellationToken ct)
        {
            Update(Phase.Routing, null);
            // Resolve explicit motor instructions without a generation round trip.
            // Compound requests and indirect language still use the local planner.
            var instructionMatch=Regex.Match(request.TrimEnd('.','!','?'),@"^(?:please )?(minimi[sz]e|maximi[sz]e|restore|scroll|click|double click|right click|move to|hover over|point to)(?: (.+))?$",RegexOptions.IgnoreCase);
            Step[] steps;
            if(instructionMatch.Success && !Regex.IsMatch(request,@"\b(and|then|after|before|next)\b|[,;]",RegexOptions.IgnoreCase))
            {
                var verb=instructionMatch.Groups[1].Value.ToLowerInvariant().Replace("ise","ize");
                var target=instructionMatch.Groups[2].Value.Trim();
                if(verb=="move to"||verb=="hover over")verb="move";
                if(verb=="point to")verb="point";
                steps=new[]{new Step{action=verb,target=target}};
            }
            else steps=await Models.Plan(request,prior,ct);
            if (steps.Length == 1 && steps[0].action == "chat")
                return null;
            if (steps.Any(s => s.action == "chat" || s.action == "screen" || s.action == "clarify"))
                return "Which window or control should I use?";
            if (steps.Length > 1 && !Regex.IsMatch(request, @"\b(and|then|after|next|before|followed by)\b|[,;]", RegexOptions.IgnoreCase))
                return "I found several possible actions. Please give me one step.";
            bool direct = DirectRequest(request);
            var results = new List<string>();
            foreach (var step in steps)
            {
                ct.ThrowIfCancellationRequested();
                var action = step.action;
                var arg = step.target.Trim();
                if (action == "site")
                {
                    var url = Website(arg);
                    var host = new Uri(url).Host;
                    string bare = Regex.Replace(host, @"^www\.", "");
                    string spoken = Regex.Replace(request.ToLowerInvariant(), @"\s+", "");
                    bool exact = Regex.IsMatch(spoken, @"(?:open|launch|start|visit|goto|takemeto|navigate(?:to)?)" + Regex.Escape(bare) + @"[.!?]*$");
                    // Unconfirmed model guesses never choose a destination. Allow explicit bare domains
                    // and unambiguous brand requests matching a simple .com homepage.
                    bool simple = bare.EndsWith(".com") && bare.Count(c => c == '.') == 1 && Regex.IsMatch(spoken, @"(?:open|launch|visit|goto|takemeto)" + Regex.Escape(bare.Substring(0, bare.Length - 4)) + @"[.!?]*$");
                    if (!direct || host != bare && !host.StartsWith("www.") || (!exact && !simple))
                        await Permit("Open " + url + " in your browser?", ct);
                    Update(Phase.Acting, "Opening " + host + "…");
                    window = await OpenSite(url, ct);
                    RememberWindow(window, "site");
                    Audit("Browser launch requested");
                    if (window == IntPtr.Zero)
                        return "Sent " + host + " to the browser. I couldn't verify its window.";
                    results.Add("Opened " + host + ".");
                    continue;
                }

                if (action == "launch")
                {
                    string app = arg.ToLowerInvariant();
                    if (o.UseTools && !new[]
                    {
                        "calculator",
                        "paint",
                        "notepad"
                    }.Contains(app))
                    {
                        var suggestion = await Models.Suggest(request, ct);
                        if (suggestion != "" && request.IndexOf(suggestion, StringComparison.OrdinalIgnoreCase) >= 0)
                            app = suggestion;
                    }

                    if (!new[]
                    {
                        "calculator",
                        "paint",
                        "notepad"
                    }.Contains(app))
                    {
                        var existing = Desktop.Windows().FirstOrDefault(h => Desktop.ProcessName(h).Equals(app, StringComparison.OrdinalIgnoreCase));
                        if (existing == IntPtr.Zero)
                            return "I couldn't match that to an installed tool. Give me its web domain or open window title.";
                        action = "switch";
                    }
                    else
                    {
                        if(!direct || request.IndexOf(app,StringComparison.OrdinalIgnoreCase)<0) await Permit("Launch " + app + "?", ct);
                        Update(Phase.Acting, null);
                        var outcome = await Desktop.Launch(app, ct);
                        results.Add(outcome);
                        if (!outcome.StartsWith("Opened "))
                            break;
                        window = Desktop.GetForegroundWindow();
                        RememberWindow(window, action);
                        continue;
                    }
                }

                bool validLast = Desktop.Usable(lastWindow) && Desktop.Pid(lastWindow) == lastPid;
                bool follow = Regex.IsMatch(request, @"\b(it|that|this|previous|back|tab|browser|again)\b", RegexOptions.IgnoreCase);
                if (validLast && (action == "restore" && Desktop.Minimized(lastWindow) || !Desktop.Usable(window) || follow && prior.StartsWith("site") && Desktop.Browser(lastWindow)))
                    window = lastWindow;
                if (action == "switch")
                {
                    if (arg.Length == 0)
                        return "Which window should I switch to?";
                    var matches = Desktop.Windows().Where(h => Desktop.Title(h).IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0 || Desktop.ProcessName(h).Equals(arg, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matches.Length != 1)
                        return "I need a unique window title for " + arg + ".";
                    window = matches[0];
                    if(!direct || request.IndexOf(arg,StringComparison.OrdinalIgnoreCase)<0) await Permit("Switch to " + Desktop.Title(window) + "?", ct);
                    await Desktop.Focus(window, ct);
                    RememberWindow(window, action);
                    results.Add("Window focused.");
                    continue;
                }

                if (!Desktop.Usable(window))
                    return "Focus the window you want me to control first.";
                if (action == "minimize" || action == "maximize" || action == "restore")
                {
                    if (Regex.IsMatch(request, @"\b(browser|tab)\b", RegexOptions.IgnoreCase) && !Desktop.Browser(window))
                    {
                        var browsers = Desktop.Windows().Where(Desktop.Browser).ToArray();
                        if (browsers.Length != 1)
                            return "Focus the browser window you want me to adjust.";
                        window = browsers[0];
                    }

                    var named = Regex.Match(request, @"^(?:please )?(?:minimi[sz]e|maximi[sz]e|restore) (?:the )?(.+?)(?: window)?[.!?]*$", RegexOptions.IgnoreCase);
                    if (named.Success && !Regex.IsMatch(named.Groups[1].Value,@"^(?:(?:this|that|my|current|active|last|previous) )?(?:it|this|that|tab|window|app|browser|screen|application)$",RegexOptions.IgnoreCase))
                    {
                        var name = named.Groups[1].Value;
                        var matching = Desktop.Windows().Where(h => Desktop.ProcessName(h).Equals(name,StringComparison.OrdinalIgnoreCase) || Desktop.Title(h).IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                        if(matching.Length!=1)return "I need a unique window title for "+name+".";
                        window=matching[0];
                    }
                    bool explicitWindow = Regex.IsMatch(request, @"\b(minimi[sz]e|maximi[sz]e|restore|hide|shrink|expand|bring .*back|fill .*screen)\b", RegexOptions.IgnoreCase);
                    if (!direct || !explicitWindow || !Regex.IsMatch(request, action.Replace("ize", "i[sz]e"), RegexOptions.IgnoreCase))
                        await Permit(action + " " + Desktop.ProcessName(window) + " window?", ct);
                    Update(Phase.Acting, action + " · " + Desktop.ProcessName(window));
                    string changed = await Desktop.ChangeWindow(window, action, Highlight, ct, o.ShowPointer);
                    RememberWindow(window, action);
                    Audit(changed);
                    results.Add(changed);
                    continue;
                }

                if (!direct && action != "point")
                    await Permit("Requested action: " + step + " in " + Desktop.ProcessName(window) + "?", ct);
                if (action == "tab")
                    action = "click";
                if (action == "click" && Regex.IsMatch(request, @"\b(hover|move (the |your )?(cursor|mouse|pointer))\b", RegexOptions.IgnoreCase))
                    action = "move";
                if (action == "click" || action == "move" || action == "point")
                    arg = Regex.Replace(arg, @"\s+(?:tab|button)$", "", RegexOptions.IgnoreCase);
                if (action == "scroll")
                    arg = arg.ToLowerInvariant();
                if (action == "move" && (arg == "up" || arg == "down") && Regex.IsMatch(request, @"\bscroll\b", RegexOptions.IgnoreCase))
                    action = "scroll";
                if (action == "type" && !request.Contains(arg))
                    return "Please give me the exact text to type.";
                if (!new[]
                {
                    "click",
                    "right click",
                    "double click",
                    "move",
                    "point",
                    "scroll",
                    "type"
                }.Contains(action))
                    throw new Exception("Unsupported desktop step.");
                if (action == "move")
                    action = "move to";
                if (action == "point")
                    action = "point to";
                string result = await Single(action + " " + arg, null, window, ct, true);
                results.Add(result);
                RememberWindow(window, step.action);
                if (!Regex.IsMatch(result, @"^(Text verified|Pointer position verified|Control changed|Highlighted |Action sent. The window changed|Focused )"))
                    break;
            }

            return string.Join("\n", results);
        }
    }
}
