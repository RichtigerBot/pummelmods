using System;
using System.Reflection;

namespace HostTools
{
    /// <summary>
    /// Connection to the mod menu (own mod, assembly "ModMenue"), via reflection only: without the menu everything works as before
    /// (end minigame: own choice on F3). Entries come from <see cref="Plugin.ModMenuItems"/>.
    /// </summary>
    internal static class MenuBridge
    {
        private static bool _checked;
        private static MethodInfo _open, _close, _toast, _notify, _card;
        private static PropertyInfo _language, _isOpen;

        /// <summary>English texts? Read anew on every use: language of the mod menu, without the menu that of the game.</summary>
        public static bool English
        {
            get
            {
                string menu = null, game = null;
                try
                {
                    menu = Find() ? _language?.GetValue(null, null) as string : null;
                    if (menu == null)
                        game = I2.Loc.LocalizationManager.CurrentLanguageCode;
                }
                catch (Exception)
                {
                    // no language known: English
                }
                return Language.IsEnglish(menu, game);
            }
        }

        public static bool Available => Find();

        /// <summary>The mod menu is open right now (false without the menu).</summary>
        public static bool IsOpen
        {
            get
            {
                try
                {
                    return Find() && _isOpen?.GetValue(null, null) is bool open && open;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public static void Open(string guid) => Call(_open, guid);

        public static void Close() => Call(_close);

        /// <summary>Notification in the menu's style; kind "ok" or "warn" for the icon. False without the menu.</summary>
        public static bool Notify(string text, string kind = null, float seconds = 3f)
        {
            if (string.IsNullOrEmpty(text) || !Find())
                return false;
            if (_notify != null)
                Call(_notify, MyPluginInfo.PLUGIN_GUID, text, kind, seconds);
            else
                Call(_toast, text, seconds); // mod menu up to 0.1.0
            return true;
        }

        /// <summary>
        /// Card with buttons, call it every frame while it should be visible. False without the menu (or with 0.1.0): then the
        /// caller shows its own.
        /// </summary>
        public static bool Card(string id, string title, string[] buttons, Action<int> pressed)
        {
            if (!Find() || _card == null)
                return false;
            try
            {
                return _card.Invoke(null, new object[] { id, MyPluginInfo.PLUGIN_GUID, title, null, null, buttons, pressed }) is bool shown && shown;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void Call(MethodInfo m, params object[] args)
        {
            if (!Find() || m == null)
                return;
            try
            {
                m.Invoke(null, args);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Mod menu: " + e.Message);
            }
        }

        private static bool Find()
        {
            if (!_checked)
            {
                _checked = true;
                Type api = Type.GetType("ModMenue.Api, ModMenue");
                _open = api?.GetMethod("Open", new[] { typeof(string) });
                _close = api?.GetMethod("Close", Type.EmptyTypes);
                _toast = api?.GetMethod("Toast", new[] { typeof(string), typeof(float) });
                _notify = api?.GetMethod("Notify", new[] { typeof(string), typeof(string), typeof(string), typeof(float) });
                _card = api?.GetMethod("Card");
                _language = api?.GetProperty("Language");
                _isOpen = api?.GetProperty("IsOpen");
            }
            return _open != null;
        }
    }
}
