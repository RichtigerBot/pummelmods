using System;
using System.Text;

namespace AvatarSkins
{
    /// <summary>
    /// Invite code for the group file server: "AVS1-" + base64url(URL + "\n" + token). One string to pass on
    /// privately instead of two config values; the installer and the status window read it.
    /// It is not encrypted: whoever has the code has the token.
    /// </summary>
    public static class InviteCode
    {
        public const string Prefix = "AVS1-";

        public static string Encode(string url, string token)
        {
            url = ServerSource.NormalizeUrl(url);
            token = (token ?? "").Trim();
            if (url == null || token.Length == 0 || token.IndexOf('\n') >= 0)
                return null;
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(url + "\n" + token));
            return Prefix + b64.TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>URL and token from a code (spaces, line breaks and quotes around it are ignored); false if invalid.</summary>
        public static bool TryDecode(string code, out string url, out string token)
        {
            url = token = null;
            if (code == null)
                return false;
            var sb = new StringBuilder();
            foreach (char c in code)
                if (!char.IsWhiteSpace(c) && c != '"' && c != '\'' && c != '`')
                    sb.Append(c);
            string s = sb.ToString();
            if (!s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            s = s.Substring(Prefix.Length).Replace('-', '+').Replace('_', '/');
            s += new string('=', (4 - s.Length % 4) % 4);
            string text;
            try { text = Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch (FormatException) { return false; }
            int nl = text.IndexOf('\n');
            if (nl <= 0)
                return false;
            string u = ServerSource.NormalizeUrl(text.Substring(0, nl));
            string t = text.Substring(nl + 1).Trim();
            if (u == null || t.Length == 0 || t.IndexOf('\n') >= 0)
                return false;
            url = u;
            token = t;
            return true;
        }
    }
}
