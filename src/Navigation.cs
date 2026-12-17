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
        static bool SafeNavigation(string verb,Target t)
        {
            if(verb!="click" || t?.Element==null) return false;
            var e=t.Element.Current;
            if(e.IsPassword || !e.IsEnabled || e.IsOffscreen || t.Label.Length>90) return false;
            if(Regex.IsMatch(t.Label,@"\b(delete|remove|pay|buy|confirm|accept|send|post|transfer|install|sign|submit|publish|close|exit|purchase|password|account|checkout|authorize|grant|allow|share|download|reset|save|discard)\b",RegexOptions.IgnoreCase)) return false;
            return e.ControlType==ControlType.TabItem || e.ControlType==ControlType.TreeItem;
        }

        static bool Selected(Target t)
        {
            try
            {
                if(t.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out object pattern))
                    return ((SelectionItemPattern)pattern).Current.IsSelected;
            }
            catch(ElementNotAvailableException){}
            return false;
        }

        async Task<string> Navigate(IntPtr window,string goal,CancellationToken ct)
        {
            var initial=Desktop.Inspect(window,o);
            var path=new List<string>();
            for(int i=0;i<4;i++)
            {
                ct.ThrowIfCancellationRequested();
                Update(Phase.Reading,"Finding "+goal+"…");
                var frame=Desktop.Inspect(window,o);
                if(frame.Pid!=initial.Pid) throw new Exception("Window changed.");
                var visible=new List<Target>();
                Desktop.Find(frame,"\0",ct,visible);
                var controls=visible.Where(t=>SafeNavigation("click",t)).ToList();
                var hits=controls.Where(t=>t.Label.Equals(goal,StringComparison.OrdinalIgnoreCase)).ToList();
                if(hits.Count>1)return "More than one tab matches. Please specify the window.";
                var next=hits.FirstOrDefault();
                bool final=next!=null;
                if(next==null)
                {
                    var available=controls.Where(t=>!Selected(t)&&!path.Contains(t.Label)).Take(40).ToList();
                    if(available.Count==0)break;
                    next=await Models.MatchControl("Choose the most relevant navigation tab to reach "+goal+". It may be a parent category. Return 0 if unrelated.",available,ct);
                }
                if(next==null||path.Contains(next.Label)) break;
                if(!Selected(next))
                {
                    Update(Phase.Acting,"Selecting "+next.Label);
                    Highlight?.Invoke(next.Box,"Select");
                    await Desktop.Focus(window,ct);
                    Desktop.Verify(frame);
                    if(!SafeNavigation("click",next))break;
                    await motor.Execute(frame,next,"click","",ct);
                    var timer=Stopwatch.StartNew();
                    while(!Selected(next)&&timer.ElapsedMilliseconds<650)await Task.Delay(35,ct);
                    if(!Selected(next))return "I couldn't verify the selection. Stopped.";
                    Audit("Selected navigation item in "+frame.App);
                }
                path.Add(next.Label);
                RememberWindow(window,"navigate");
                if(final)return "Selected "+string.Join(" → ",path)+".";
                await Task.Delay(130,ct);
            }
            return (path.Count==0?"":"Reached "+path.Last()+". ")+"I couldn't locate a verified navigation item for "+goal+".";
        }
    }
}
