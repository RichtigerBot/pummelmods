using System.Text;

namespace ModMenue.Logic
{
    /// <summary>Make technical names from configs readable.</summary>
    public static class NameFormat
    {
        /// <summary>"PausemenueKnopfFuerAlle" → "Pausemenue Knopf Fuer Alle", "show_hats" → "Show hats", "UIScale" → "UI Scale".</summary>
        public static string Humanize(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "";
            var sb = new StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_' || c == '-')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
                        sb.Append(' ');
                    continue;
                }
                if (i > 0 && sb.Length > 0 && sb[sb.Length - 1] != ' ')
                {
                    char p = name[i - 1];
                    bool next = i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (char.IsUpper(c) && (char.IsLower(p) || char.IsDigit(p) || (char.IsUpper(p) && next)))
                        sb.Append(' ');
                    else if (char.IsDigit(c) && char.IsLetter(p))
                        sb.Append(' ');
                }
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s;
        }

        /// <summary>Shorten plugin names: "Host Tools (Pummel Party)" → "Host Tools".</summary>
        public static string PluginTitle(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "?";
            string s = name.Replace("(Pummel Party)", "").Replace("Pummel Party", "").Trim();
            s = s.Trim('-', '–', ':', ' ');
            return s.Length > 0 ? s : name;
        }

        /// <summary>Show a number briefly: whole numbers without decimals, otherwise at most two decimals.</summary>
        public static string Number(double v, bool isInteger)
        {
            if (isInteger)
                return ((long)System.Math.Round(v)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
