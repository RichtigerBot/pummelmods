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

        /// <summary>URL for winebrowser: always with drive letter (file:///Z:/home/…). winebrowser treats a URL with a
        /// Unix path (file:///home/…) as a Windows path and hands xdg-open "file://home\user\…", which opens nothing.</summary>
        public static string WineUrl(string path)
        {
            string p = (path ?? "").Replace('\\', '/');
            return Url(p.StartsWith("/") ? "Z:" + p : p);
        }

        /// <summary>The mod menu opens with F4. An unmodified F4 as StatusKey would be bound twice, so it is cleared once.</summary>
        public static bool StatusKeyClashes(string mainKey, bool hasModifiers, bool modMenuLoaded) =>
            modMenuLoaded && !hasModifiers && mainKey == "F4";
    }
}
