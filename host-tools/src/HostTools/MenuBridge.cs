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
        private static MethodInfo _open, _close, _toast;
        private static PropertyInfo _language;

        /// <summary>Language of the mod menu ("de"/"en"); German without the menu.</summary>
        public static bool English
        {
            get
            {
                if (!Find() || _language == null)
                    return false;
                try
                {
                    return (_language.GetValue(null, null) as string) == "en";
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public static bool Available => Find();

        public static void Open(string guid) => Call(_open, guid);

        public static void Close() => Call(_close);

        public static void Toast(string text, float seconds = 3f)
        {
            if (!string.IsNullOrEmpty(text))
                Call(_toast, text, seconds);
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
                Plugin.Log.LogWarning("Mod-Menü: " + e.Message);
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
                _language = api?.GetProperty("Language");
            }
            return _open != null;
        }
    }
}
