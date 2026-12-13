using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using ModMenue.Logic;
using UnityEngine;

namespace ModMenue
{
    /// <summary>One menu for all mods: settings and actions, in the game's style. Changes nothing in the game itself.</summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInProcess("PummelParty.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> Key;
        internal static ConfigEntry<bool> PadHold;
        internal static ConfigEntry<float> PadHoldSeconds;
        internal static ConfigEntry<float> Scale;
        internal static ConfigEntry<LanguageSetting> Language;

        private static readonly HashSet<string> Logged = new HashSet<string>();
        private readonly HoldTrigger _hold = new HoldTrigger(0.6f);

        private void Awake()
        {
            Log = Logger;
            RenameOldConfig();
            const string s = "Menu";
            Key = Config.Bind(s, "Key", new KeyboardShortcut(KeyCode.F4),
                new ConfigDescription("Opens and closes the mod menu.", null,
                    "ModMenu.Section.de=Menü", "ModMenu.Section.en=Menu",
                    "ModMenu.Label.de=Taste für das Menü", "ModMenu.Label.en=Menu key",
                    "ModMenu.Detail.de=Öffnet und schließt das Mod-Menü."));
            Language = Config.Bind(s, "Language", LanguageSetting.Auto,
                new ConfigDescription("Language of the menu. Auto = same as the game (German, otherwise English).", null,
                    "ModMenu.Label.de=Sprache", "ModMenu.Label.en=Language",
                    "ModMenu.Detail.de=Sprache des Menüs. Auto = wie das Spiel (Deutsch, sonst Englisch)."));
            PadHold = Config.Bind(s, "ControllerHoldBack", true,
                new ConfigDescription("Holding Select/Back on a controller opens the menu (a short press stays with the game).", null,
                    "ModMenu.Label.de=Controller: Select/Back halten", "ModMenu.Label.en=Controller: hold Select/Back",
                    "ModMenu.Detail.de=Am Controller Select/Back lange halten öffnet das Menü (kurz drücken bleibt beim Spiel)."));
            PadHoldSeconds = Config.Bind(s, "HoldSeconds", 0.6f,
                new ConfigDescription("How long Select/Back has to be held.", new AcceptableValueRange<float>(0.3f, 2f),
                    "ModMenu.Label.de=Haltedauer (Sekunden)", "ModMenu.Label.en=Hold time (seconds)",
                    "ModMenu.Detail.de=Wie lange Select/Back gehalten werden muss."));
            Scale = Config.Bind(s, "Scale", 1f,
                new ConfigDescription("Size of the menu.", new AcceptableValueRange<float>(0.7f, 1.3f),
                    "ModMenu.Label.de=Größe des Menüs", "ModMenu.Label.en=Menu size", "ModMenu.Detail.de=Größe des Menüs."));
            Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded, key {Key.Value}");
        }

        private void Update()
        {
            try
            {
                PadInput.Poll();
                if (MenuView.Capturing)
                {
                    MenuView.Tick();
                    return;
                }
                bool toggle = Key.Value.IsDown() && !TypingInField();
                _hold.Duration = PadHoldSeconds.Value;
                if (PadHold.Value && _hold.Update(PadInput.BackHeld, Time.unscaledTime))
                    toggle = true;
                if (toggle)
                {
                    if (MenuView.IsOpen)
                        MenuView.Close();
                    else
                        MenuView.Open(null);
                    return;
                }
                MenuView.Tick();
            }
            catch (Exception e)
            {
                LogOnce("update:" + e.GetType().Name + e.Message, "Update: " + e);
            }
        }

        private void LateUpdate()
        {
            try
            {
                Toasts.Tick();
            }
            catch (Exception e)
            {
                LogOnce("toast", "Hints: " + e);
            }
        }

        private void OnDestroy()
        {
            MenuView.Close();
            MenuView.Destroy();
            Toasts.Destroy();
        }

        /// <summary>Config section and keys up to 0.1.0 were German; they are renamed once, values stay.</summary>
        private static readonly ConfigRename.Section[] RenamedSections =
        {
            new ConfigRename.Section("Menü", "Menu", "Taste", "Key", "Sprache", "Language", "ControllerBackHalten", "ControllerHoldBack",
                "HaltedauerSekunden", "HoldSeconds", "Groesse", "Scale"),
        };

        private void RenameOldConfig()
        {
            try
            {
                string path = Config.ConfigFilePath;
                if (!System.IO.File.Exists(path))
                    return;
                string renamed = ConfigRename.Apply(System.IO.File.ReadAllText(path), RenamedSections);
                if (renamed == null)
                    return;
                System.IO.File.WriteAllText(path, renamed);
                Config.Reload();
                Logger.LogInfo("Config: German section and key names renamed to English, values kept.");
            }
            catch (Exception e)
            {
                Logger.LogWarning("Config rename: " + e.Message);
            }
        }

        /// <summary>"de" or "en": the setting, with Auto the language of the game.</summary>
        internal static string CurrentLanguage()
        {
            string game = null;
            try
            {
                game = I2.Loc.LocalizationManager.CurrentLanguageCode;
            }
            catch (Exception e)
            {
                LogOnce("lang", "Game language: " + e.Message);
            }
            return Lang.Resolve(Language?.Value ?? LanguageSetting.Auto, game);
        }

        /// <summary>Typing into a text field right now (e.g. chat): then the menu key does nothing.</summary>
        private static bool TypingInField()
        {
            var es = UnityEngine.EventSystems.EventSystem.GetSystem(0); // like the game's chat
            GameObject go = es != null ? es.currentSelectedGameObject : null;
            if (go == null)
                return false;
            var tmp = go.GetComponent<TMPro.TMP_InputField>();
            if (tmp != null && tmp.isFocused)
                return true;
            var legacy = go.GetComponent<UnityEngine.UI.InputField>();
            return legacy != null && legacy.isFocused;
        }

        /// <summary>Log an error only once, so errors per frame do not flood the log.</summary>
        internal static void LogOnce(string id, string message)
        {
            if (Logged.Add(id))
                Log?.LogError(message);
        }
    }
}
