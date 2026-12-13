using System;

namespace ModMenue
{
    /// <summary>
    /// For other mods, via reflection (no reference needed):
    /// <c>Type.GetType("ModMenue.Api, ModMenue")?.GetMethod("Open")?.Invoke(null, new object[] { "my.guid" })</c>.
    /// A mod reports entries through a public method <c>IEnumerable ModMenuItems()</c> of its plugin class
    /// (layout see <see cref="Logic.ItemSpec"/>).
    /// </summary>
    public static class Api
    {
        /// <summary>Open the menu on the page of the mod with this GUID (null = the page that was open last).</summary>
        public static bool Open(string pluginGuid)
        {
            try
            {
                MenuView.Open(pluginGuid);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Api.Open: " + e);
                return false;
            }
        }

        public static void Close() => MenuView.Close();

        public static bool IsOpen => MenuView.IsOpen;

        /// <summary>Language of the menu, "de" or "en". Other mods can use it for their entries.</summary>
        public static string Language => Plugin.CurrentLanguage();

        /// <summary>Short hint at the top of the screen, in the menu's style.</summary>
        public static void Toast(string text, float seconds)
        {
            try
            {
                Toasts.Show(text, seconds);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Api.Toast: " + e);
            }
        }
    }
}
