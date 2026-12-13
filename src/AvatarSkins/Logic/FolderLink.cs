using System.Text;

namespace AvatarSkins
{
    /// <summary>Folder path → file:/// URL for Application.OpenURL (Windows and Wine paths, spaces and # escaped).</summary>
    public static class FolderLink
    {
        public static string Url(string path)
        {
            string p = (path ?? "").Replace('\\', '/');
            var sb = new StringBuilder(p.StartsWith("/") ? "file://" : "file:///");
            foreach (char c in p)
                switch (c)
                {
                    case ' ': sb.Append("%20"); break;
                    case '#': sb.Append("%23"); break;
                    case '%': sb.Append("%25"); break;
                    case '?': sb.Append("%3F"); break;
                    default: sb.Append(c); break;
                }
            if (!p.EndsWith("/"))
                sb.Append('/');
            return sb.ToString();
        }

        /// <summary>Windows path under Wine → Unix path, for drive Z: (Wine maps it to /). Other drives: null.</summary>
        public static string WineUnixPath(string path)
        {
            string p = (path ?? "").Replace('\\', '/');
            if (p.Length >= 2 && (p[0] == 'Z' || p[0] == 'z') && p[1] == ':')
            {
                p = p.Substring(2);
                return p.StartsWith("/") ? p : "/" + p;
            }
            return p.StartsWith("/") ? p : null;
        }

        /// <summary>The mod menu opens with F4. An unmodified F4 as StatusKey would be bound twice, so it is cleared once.</summary>
        public static bool StatusKeyClashes(string mainKey, bool hasModifiers, bool modMenuLoaded) =>
            modMenuLoaded && !hasModifiers && mainKey == "F4";
    }
}
