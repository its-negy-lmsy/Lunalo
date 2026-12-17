using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Lunalo
{
    enum Role
    {
        Omni,
        Decision,
        Holo,
        Tools,
        Memory
    }

    enum Phase
    {
        Ready,
        Listening,
        Transcribing,
        Routing,
        Reading,
        Thinking,
        Reviewing,
        Acting,
        Speaking,
        Stopped,
        Error
    }

    static class Disk
    {
        public static readonly string Root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        public static string FileAt(string path) => Path.Combine(Root, path);
        public static bool Testing;
        public static string Cache(string name) => FileAt("cache/" + (Testing && name.EndsWith(".dat") ? "test-" : "") + name);
        public static JavaScriptSerializer Json => new JavaScriptSerializer
        {
            MaxJsonLength = 32000000
        };

        public static string Encode(string s) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));
        public static string Decode(string s) => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser));
        public static T Read<T>(string name)
            where T : new() => File.Exists(Cache(name)) ? Json.Deserialize<T>(Decode(File.ReadAllText(Cache(name)))) : new T();
        public static void Save(string name, object obj)
        {
            string p = Cache(name);
            File.WriteAllText(p + ".new", Encode(Json.Serialize(obj)));
            if (File.Exists(p))
                File.Replace(p + ".new", p, null);
            else
                File.Move(p + ".new", p);
        }

        public static void Init()
        {
            Directory.CreateDirectory(Cache(""));
            foreach (string k in new[]
            {
                "TEMP",
                "TMP",
                "LLAMA_CACHE",
                "HF_HOME"
            }

            )
                Environment.SetEnvironmentVariable(k, Cache(""));
            Directory.SetCurrentDirectory(Root);
        }
    }

    class Options
    {
        public bool Silver, Light = true, ShowPointer = true, Watch, Mic, Hands = true, StartVoice, VoiceSetup, Semantic = true, Router = true, Speak = true, Neural = true, UseTools = true;
        public int Width = 1280, Days = 30, Layers = 99, Context = 4096, Input = -1, Output = -1;
        public string Exclude = "keepass,bitwarden,1password,credential,bank,password,lastpass", Voice = "", Provider = "Local", Url = "", Key = "", Model = "";
        public Options Copy() => (Options)MemberwiseClone();
    }

    class Entry
    {
        public DateTime Time;
        public string Text;
        public double[] Vector;
    }

    class Journal
    {
        readonly List<Entry> notes = Disk.Read<List<Entry>>("notes.dat");
        public List<string> History = Disk.Read<List<string>>("history.dat");
        public void Audit(string type)
        {
            History.Insert(0, DateTime.Now.ToString("MM-dd HH:mm:ss") + "   " + type);
            History = History.Take(100).ToList();
            Disk.Save("history.dat", History);
        }

        public void Trim(int days)
        {
            notes.RemoveAll(e => days == 0 || e.Time < DateTime.UtcNow.AddDays(-days));
            Disk.Save("notes.dat", notes);
        }

        public void Clear()
        {
            Trim(0);
            History.Clear();
            Disk.Save("history.dat", History);
        }

        public void Store(string text, double[] vector)
        {
            notes.Insert(0, new Entry { Time = DateTime.UtcNow, Text = text, Vector = vector });
            if (notes.Count > 200)
                notes.RemoveAt(200);
            Disk.Save("notes.dat", notes);
        }

        public int Count => notes.Count;

        public static double Score(double[] a, double[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
                return 0;
            double aa = 0, bb = 0, ab = 0;
            for (int i = 0; i < a.Length; i++)
            {
                aa += a[i] * a[i];
                bb += b[i] * b[i];
                ab += a[i] * b[i];
            }

            return ab / Math.Max(1e-9, Math.Sqrt(aa * bb));
        }

        public string Find(string text, double[] vector)
        {
            var words = System.Text.RegularExpressions.Regex.Split(text.ToLowerInvariant(), @"\W+").Where(w => w.Length > 2);
            return string.Join("\n", notes.Select(n => new { n.Text, S = Score(n.Vector, vector) + words.Count(w => n.Text.ToLowerInvariant().Contains(w)) * .75 }).Where(r => r.S > .69 || text == "").OrderByDescending(r => r.S).Take(3).Select(r => r.Text));
        }
    }
}
