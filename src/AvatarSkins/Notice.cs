using System;
using System.Reflection;

namespace AvatarSkins
{
    /// <summary>
    /// Notifications and cards of the mod menu (own mod, assembly "ModMenue"), via reflection only. Every method returns false
    /// without the menu (or with an older one); the caller then draws its own simple version.
    /// </summary>
    internal static class Notice
    {
        private static MethodInfo _notify, _card;
        private static bool _found;

        /// <summary>Short notification; kind "ok" or "warn" for the icon.</summary>
        internal static bool Show(string text, string kind = null, float seconds = 2.5f) =>
            Find() && Call(_notify, MyPluginInfo.PLUGIN_GUID, text, kind, seconds);

        /// <summary>
        /// Card with title, text and buttons ("+" in front = green, "-" = red). Call it every frame while it should be visible,
        /// without a call it disappears.
        /// </summary>
        internal static bool Card(string id, string title, string text, string kind = null, string[] buttons = null, Action<int> pressed = null) =>
            Find() && Call(_card, id, MyPluginInfo.PLUGIN_GUID, title, text, kind, buttons, pressed);

        internal static bool Available => Find();

        private static bool Call(MethodInfo m, params object[] args)
        {
            try
            {
                return !(m.Invoke(null, args) is bool shown) || shown;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("mod menu: " + e.Message);
                _notify = _card = null; // stays off, no error every frame
                return false;
            }
        }

        private static bool Find()
        {
            if (!_found)
            {
                // the mod menu may be loaded after this mod: search again until it is there
                if (!AvatarSync.ModMenuLoaded)
                    return false;
                _found = true;
                Type api = Type.GetType("ModMenue.Api, ModMenue");
                _notify = api?.GetMethod("Notify", new[] { typeof(string), typeof(string), typeof(string), typeof(float) });
                _card = api?.GetMethod("Card");
            }
            return _notify != null && _card != null;
        }
    }
}
