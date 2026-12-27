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

        /// <summary>
        /// Notification at the top of the screen with name, colour and icon of the mod. <paramref name="kind"/>:
        /// "ok" (tick), "warn" (warning sign), anything else = the mod's own icon. The same text again only extends the time.
        /// </summary>
        public static void Notify(string pluginGuid, string text, string kind, float seconds)
        {
            try
            {
                Toasts.Show(pluginGuid, text, kind, seconds);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Api.Notify: " + e);
            }
        }

        /// <summary>
        /// Card with title, text and buttons for questions and longer hints. Call it in every frame in which it should be
        /// visible; without a call it disappears by itself. <paramref name="id"/> names the card within the mod, buttons may
        /// start with "+" (green) or "-" (red), <paramref name="pressed"/> gets the index of the clicked one.
        /// The mod makes the mouse pointer visible and handles its own keys. False if the card could not be shown.
        /// </summary>
        public static bool Card(string id, string pluginGuid, string title, string text, string kind, string[] buttons, Action<int> pressed)
        {
            try
            {
                Toasts.Card(id, pluginGuid, title, text, kind, buttons, pressed);
                return true;
            }
            catch (Exception e)
            {
                Plugin.LogOnce("card:" + e.GetType().Name + e.Message, "Api.Card: " + e);
                return false;
            }
        }

        /// <summary>Like <see cref="Notify"/> without a mod: neutral tile, info icon.</summary>
        public static void Toast(string text, float seconds)
        {
            try
            {
                Toasts.Show(null, text, null, seconds);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Api.Toast: " + e);
            }
        }
    }
}
