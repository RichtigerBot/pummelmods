using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>Task 029: notes "this looks wrong" from the radial menu. One JSON object per line in reports.jsonl, so a broken line
    /// never costs the others. Stays on this computer.</summary>
    public static class ReportLog
    {
        public const int MaxNote = 500;

        /// <summary>One report. control null = the avatar as a whole. state = values that differ from the defaults.</summary>
        public static JObject Build(string id, DateTime now, string version, string avatar, DateTime? avatarTime, string menu,
            ExpressionControl control, int value, IDictionary<string, int> state, string note)
        {
            var o = new JObject
            {
                ["id"] = id, ["time"] = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), ["version"] = version,
                ["avatar"] = avatar,
                ["avatarTime"] = avatarTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), // converted again since?
                ["menu"] = menu,
            };
            if (control != null)
                o["entry"] = new JObject
                {
                    ["param"] = control.Param, ["name"] = control.Name, ["path"] = control.Path, ["kind"] = control.Kind,
                    ["value"] = value, ["option"] = Option(control, value),
                };
            o["state"] = JObject.FromObject(state ?? new Dictionary<string, int>());
            o["note"] = CleanNote(note);
            return o;
        }

        /// <summary>Readable value of an entry: "on", "50 %", the name of the choice.</summary>
        public static string Option(ExpressionControl c, int value) =>
            c.IsRadial ? value + " %" : value >= 0 && value < c.Options.Length ? c.Options[value] : "";

        public static string CleanNote(string note)
        {
            note = (note ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            return note.Length > MaxNote ? note.Substring(0, MaxNote) : note;
        }

        public static void Append(string file, JObject report)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string lead = ""; // the game ended while writing: start on a new line
            if (File.Exists(file))
                using (var f = File.OpenRead(file))
                    if (f.Length > 0)
                    {
                        f.Seek(-1, SeekOrigin.End);
                        if (f.ReadByte() != '\n')
                            lead = "\n";
                    }
            File.AppendAllText(file, lead + report.ToString(Formatting.None) + "\n", new UTF8Encoding(false));
        }

        /// <summary>Takes a report back; false if it is not there. All other lines stay as they are.</summary>
        public static bool Remove(string file, string id)
        {
            if (!File.Exists(file))
                return false;
            var lines = File.ReadAllLines(file).ToList();
            int at = lines.FindLastIndex(l => IdOf(l) == id);
            if (at < 0)
                return false;
            lines.RemoveAt(at);
            File.WriteAllText(file, string.Concat(lines.Select(l => l + "\n").ToArray()), new UTF8Encoding(false));
            return true;
        }

        private static string IdOf(string line)
        {
            try { return (string)JObject.Parse(line)["id"]; }
            catch (Exception) { return null; }
        }
    }
}
