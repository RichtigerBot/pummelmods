using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace HostTools
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInProcess("PummelParty.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            RenameOldConfig();
            Consolation.Bind(Config);
            SaveTools.Bind(Config);
            ChestDiagnostics.Bind(Config);
            LookAroundView.Bind(Config);
            MinigameEnd.Bind(Config);
            ItemGiver.Bind(Config);
            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            _harmony.PatchAll(typeof(Consolation));
            _harmony.PatchAll(typeof(SaveTools));
            _harmony.PatchAll(typeof(ChestDiagnostics));
            _harmony.PatchAll(typeof(LookAroundView));
            _harmony.PatchAll(typeof(LookAroundView.Ui));
            _harmony.PatchAll(typeof(MinigameEnd));
            TurnArrow.Init();
            Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded. Consolation items: {(Consolation.Enabled ? "on" : "off")}");
        }

        /// <summary>Config sections and keys up to 0.4.0 were German; they are renamed once, values stay.</summary>
        internal static readonly ConfigRename.Section[] RenamedSections =
        {
            new ConfigRename.Section("TrostItems", "ConsolationItems", "Aktiv", "Enabled", "Fenster", "Window",
                "MindestensHinten", "MinTimesAtBottom", "HinterstePlaetze", "BottomPlaces", "Abklingzeit", "Cooldown"),
            new ConfigRename.Section("Speichern", "Saving", "Taste", "Key", "ZugStaende", "TurnSaves", "Kopie", "Backup",
                "KopieOrdner", "BackupFolder", "KopienBehalten", "BackupsKept", "KopienMaxTage", "BackupMaxAgeDays"),
            new ConfigRename.Section("Diagnose", "Diagnostics", "TruhenLog", "ChestLog"),
            new ConfigRename.Section("Umschauen", "LookAround", "Aktiv", "Enabled", "Taste", "Key"),
            new ConfigRename.Section("Minigame beenden", "EndMinigame", "Taste", "Key", "PausemenueKnopfFuerAlle", "PauseMenuButtonForAll"),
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

        /// <summary>
        /// Entries for the mod menu (own mod <c>modmenue.pummelparty</c>, via reflection, no reference).
        /// Layout: IDictionary with Kind, Section, Label, Detail, Key, Blocked, Run.
        /// </summary>
        public IEnumerable ModMenuItems()
        {
            bool en = MenuBridge.English;
            var items = new List<object>(MinigameEnd.MenuItems(en))
            {
                new Dictionary<string, object>
                {
                    ["Kind"] = "Button",
                    ["Section"] = en ? "Saving" : "Spielstand",
                    ["Label"] = en ? "Save game" : "Spielstand speichern",
                    ["Detail"] = en
                        ? "Saves safely to disk at the start of the next turn (even where the game would not write otherwise). Host only, on the board only."
                        : "Speichert zu Beginn des nächsten Zugs sicher auf die Platte (auch wenn das Spiel dort sonst nicht schreibt). Nur Host, nur auf dem Brett.",
                    ["Blocked"] = (Func<string>)(() => SaveTools.BlockedReason(MenuBridge.English)),
                    ["Run"] = (Action)SaveTools.Press,
                },
            };
            items.AddRange(ItemGiver.MenuItems(en));
            return items;
        }

        private void Update()
        {
            try
            {
                SaveTools.Update();
                LookAroundView.Update();
                MinigameEnd.Update();
                ItemGiver.Update();
            }
            catch (System.Exception e)
            {
                Logger.LogError("Update: " + e);
            }
        }

        private void OnGUI()
        {
            try
            {
                MinigameEnd.OnGUI();
            }
            catch (System.Exception e)
            {
                Logger.LogError("OnGUI: " + e);
            }
        }

        private void LateUpdate()
        {
            try
            {
                LookAroundView.LateUpdate();
                TurnArrow.LateUpdate();
                ItemWindow.LateTick();
            }
            catch (System.Exception e)
            {
                Logger.LogError("LateUpdate: " + e);
            }
        }

        private void OnDestroy()
        {
            TurnArrow.Shutdown();
            ItemWindow.Destroy();
            _harmony?.UnpatchSelf();
        }
    }
}
