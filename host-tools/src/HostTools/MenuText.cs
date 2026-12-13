using BepInEx.Configuration;

namespace HostTools
{
    /// <summary>
    /// Config description with display names and both languages for the mod menu (tags "ModMenu.…", text only, no reference).
    /// The config file shows the English text; the German text goes into "ModMenu.Detail.de".
    /// </summary>
    internal static class MenuText
    {
        public static ConfigDescription Desc(string de, string labelDe, string labelEn, string en,
            string sectionDe = null, string sectionEn = null)
        {
            var tags = new System.Collections.Generic.List<object>
            {
                "ModMenu.Label.de=" + labelDe, "ModMenu.Label.en=" + labelEn,
                "ModMenu.Detail.de=" + de, "ModMenu.Detail.en=" + en,
            };
            if (sectionDe != null)
                tags.Add("ModMenu.Section.de=" + sectionDe);
            if (sectionEn != null)
                tags.Add("ModMenu.Section.en=" + sectionEn);
            return new ConfigDescription(en, null, tags.ToArray());
        }
    }
}
