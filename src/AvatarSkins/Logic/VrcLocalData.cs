using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>
    /// Task 021: takes the menu values from VRChat's saved avatar parameters
    /// (LocalLow/VRChat/VRChat/LocalAvatarData/usr_…/avtr_…, JSON with "animationParameters": [{name, value}]).
    /// The upload ID of the own copy differs from the one in the Unity project, so the file is chosen by how many of
    /// the avatar's menu parameters it contains (then the newest).
    /// </summary>
    public static class VrcLocalData
    {
        public sealed class Result
        {
            public Dictionary<string, int> State = new Dictionary<string, int>();
            /// <summary>Menu entries whose parameter the file has and whose value was taken.</summary>
            public int Matched;
            /// <summary>Parameters in the file that the menu has, but with a value no option uses.</summary>
            public readonly List<string> Unmatched = new List<string>();
        }

        /// <summary>Parameter name → value; empty if the text is not such a file.</summary>
        public static Dictionary<string, float> Parse(string json)
        {
            var res = new Dictionary<string, float>(StringComparer.Ordinal);
            JToken root;
            try { root = JToken.Parse(json ?? ""); }
            catch (Exception) { return res; }
            if (!((root as JObject)?["animationParameters"] is JArray list))
                return res;
            foreach (var t in list)
            {
                if (!(t is JObject o) || !(o["name"] is JValue n) || n.Type != JTokenType.String)
                    continue;
                var v = o["value"];
                if (v == null)
                    continue;
                if (v.Type == JTokenType.Boolean)
                    res[(string)n] = (bool)v ? 1f : 0f;
                else if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float)
                    res[(string)n] = (float)v;
            }
            return res;
        }

        /// <summary>At least half of the menu parameters (and 3): FERN found 10 of 99 in a file of another avatar.</summary>
        public static int MinScore(int controls) => Math.Max(Math.Min(3, controls), (controls + 1) / 2);

        /// <summary>How many menu parameters the file contains.</summary>
        public static int Score(ExpressionData data, IDictionary<string, float> values)
        {
            int n = 0;
            foreach (var c in data.Controls)
                if (values.ContainsKey(c.Param))
                    n++;
            return n;
        }

        /// <summary>Menu state from VRChat values: slider 0–1 → 0–100 %, toggle/choice → the option with that value.</summary>
        public static Result ToState(ExpressionData data, IDictionary<string, float> values)
        {
            var r = new Result();
            foreach (var c in data.Controls)
            {
                if (!values.TryGetValue(c.Param, out float v))
                    continue;
                if (c.IsRadial)
                {
                    r.State[c.Param] = (int)Math.Round(Math.Max(0f, Math.Min(1f, v)) * ExpressionData.RadialSteps);
                    r.Matched++;
                    continue;
                }
                int best = -1;
                for (int i = 0; i < c.ParamValues.Length; i++)
                    if (Math.Abs(c.ParamValues[i] - v) < 0.01f)
                    {
                        best = i;
                        break;
                    }
                if (best >= 0)
                {
                    r.State[c.Param] = best;
                    r.Matched++;
                }
                else
                    r.Unmatched.Add(c.Param);
            }
            return r;
        }

        /// <summary>LocalAvatarData folders to search: the configured one, Windows' LocalLow, and under Proton the VRChat
        /// prefix (app 438100) in the game's Steam library and in ~/.local/share/Steam.</summary>
        public static List<string> Folders(string configured, string localAppData, string gameDir, string home)
        {
            const string Rel = "AppData/LocalLow/VRChat/VRChat/LocalAvatarData";
            const string Prefix = "compatdata/438100/pfx/drive_c/users/steamuser/";
            var res = new List<string>();
            void Add(string p)
            {
                if (string.IsNullOrEmpty(p))
                    return;
                p = p.Replace('\\', '/').TrimEnd('/');
                if (!res.Contains(p))
                    res.Add(p);
            }
            Add(configured);
            if (!string.IsNullOrEmpty(localAppData))
                Add(localAppData.Replace('\\', '/').TrimEnd('/') + "/../LocalLow/VRChat/VRChat/LocalAvatarData");
            if (!string.IsNullOrEmpty(gameDir))
            {
                string g = gameDir.Replace('\\', '/').TrimEnd('/');
                int i = g.LastIndexOf("/steamapps/", StringComparison.OrdinalIgnoreCase);
                if (i >= 0)
                    Add(g.Substring(0, i) + "/steamapps/" + Prefix + Rel);
            }
            if (!string.IsNullOrEmpty(home) && home.StartsWith("/"))
                Add("Z:" + home.TrimEnd('/') + "/.local/share/Steam/steamapps/" + Prefix + Rel);
            return res;
        }

        /// <summary>A file that fits the avatar (several uploads of one avatar each have their own file).</summary>
        public sealed class Candidate
        {
            public string File;
            public int Score;
            public DateTime Time;
            public Dictionary<string, float> Values;

            /// <summary>Under Proton (Linux VRChat) or Windows.</summary>
            public string Source => File.Replace('\\', '/').IndexOf("/compatdata/", StringComparison.OrdinalIgnoreCase) >= 0 ? "Linux" : "Windows";

            public string Label => Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · " + Source + " · " +
                (Path.GetFileName(File).Length > 13 ? Path.GetFileName(File).Substring(0, 13) : Path.GetFileName(File));
        }

        /// <summary>All files that fit (most matching parameters first, then newest).</summary>
        public static List<Candidate> FindAll(ExpressionData data, IEnumerable<string> folders)
        {
            var res = new List<Candidate>();
            foreach (var dir in folders)
            {
                string[] files;
                try { files = Directory.Exists(dir) ? Directory.GetFiles(dir, "avtr_*", SearchOption.AllDirectories) : new string[0]; }
                catch (Exception) { continue; }
                foreach (var f in files)
                {
                    Dictionary<string, float> v;
                    DateTime t;
                    try
                    {
                        v = Parse(File.ReadAllText(f));
                        t = File.GetLastWriteTimeUtc(f);
                    }
                    catch (Exception) { continue; }
                    int s = Score(data, v);
                    if (s == 0 || s < MinScore(data.Controls.Count))
                        continue; // only shared parameters (VRCEmote, GoGo Loco …): another avatar
                    if (!res.Exists(c => string.Equals(c.File.Replace('\\', '/'), f.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)))
                        res.Add(new Candidate { File = f, Score = s, Time = t, Values = v });
                }
            }
            res.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : b.Time.CompareTo(a.Time));
            return res;
        }

        /// <summary>Best file in the folders (most matching parameters, then newest); null if none matches.</summary>
        public static string FindBest(ExpressionData data, IEnumerable<string> folders, out Dictionary<string, float> values)
        {
            var all = FindAll(data, folders);
            values = all.Count > 0 ? all[0].Values : null;
            return all.Count > 0 ? all[0].File : null;
        }
    }
}
