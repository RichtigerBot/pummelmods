using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using ZP.Net;

namespace HostTools
{
    /// <summary>
    /// Task 015: save the game by key at the start of the next turn, keep more turn saves,
    /// copy every saved file into an own folder. Changes nothing in the game flow.
    /// </summary>
    internal static class SaveTools
    {
        private static ConfigEntry<KeyboardShortcut> _key;
        private static ConfigEntry<int> _maxTurnSaves;
        private static ConfigEntry<bool> _backup;
        private static ConfigEntry<string> _backupDir;
        private static ConfigEntry<int> _keepCount, _maxAgeDays;
        private static readonly SaveRequest Request = new SaveRequest();

        public static void Bind(ConfigFile cfg)
        {
            const string s = "Saving";
            _key = cfg.Bind(s, "Key", KeyboardShortcut.Empty,
                MenuText.Desc("Host: Spielstand zu Beginn des nächsten Zugs sicher speichern (auch wenn das Spiel dort sonst nicht auf die Platte schreibt). "
                + "Standard: keine Taste, Speichern geht über das Mod-Menü (F4). Hier optional eine zusätzliche Taste.",
                    "Taste: Spielstand speichern", "Key: save game",
                    "Host: save the game safely at the start of the next turn. Default: no key, saving is done from the mod menu (F4). Optionally set an extra key here.", "Speichern", "Saving"));
            _maxTurnSaves = cfg.Bind(s, "TurnSaves", 20,
                MenuText.Desc("Wie viele Zug-Stände pro Partie aufbewahrt werden (Spiel-Standard: 4). 0 = Spiel-Standard nicht ändern.",
                    "Zug-Stände behalten", "Turn saves kept",
                    "How many turn saves are kept per match (game default: 4). 0 = keep the game default."));
            _backup = cfg.Bind(s, "Backup", true,
                MenuText.Desc("Nach jedem Speichern eine Kopie von BoardSaves.pps in den Kopie-Ordner legen.",
                    "Kopie nach dem Speichern", "Backup after saving",
                    "After every save, put a copy of BoardSaves.pps into the backup folder."));
            _backupDir = cfg.Bind(s, "BackupFolder", "",
                MenuText.Desc("Ordner für die Kopien. Leer = BepInEx/data/host-tools/saves im Spielordner.",
                    "Kopie-Ordner", "Backup folder",
                    "Folder for the backups. Empty = BepInEx/data/host-tools/saves in the game folder."));
            _keepCount = cfg.Bind(s, "BackupsKept", 50,
                MenuText.Desc("Höchstens so viele Kopien behalten, ältere werden gelöscht. 0 = unbegrenzt.",
                    "Kopien behalten", "Backups kept",
                    "Keep at most this many backups, older ones are deleted. 0 = unlimited."));
            _maxAgeDays = cfg.Bind(s, "BackupMaxAgeDays", 30,
                MenuText.Desc("Kopien, die älter sind, werden gelöscht. 0 = unbegrenzt. Die neueste Kopie bleibt immer.",
                    "Kopien höchstens (Tage)", "Backups max age (days)",
                    "Backups older than this are deleted. 0 = unlimited. The newest backup is always kept."));
        }

        private static string BackupDir =>
            string.IsNullOrWhiteSpace(_backupDir.Value)
                ? Path.Combine(Path.Combine(Path.Combine(Paths.BepInExRootPath, "data"), "host-tools"), "saves")
                : _backupDir.Value;

        private static bool OnBoard =>
            GameManager.partyGameMode == PartyGameMode.BoardGame && GameManager.Board != null;

        /// <summary>From Plugin.Update.</summary>
        public static void Update()
        {
            if (_key.Value.IsDown())
                Press();
        }

        /// <summary>Request a save (key or mod menu). Hint in the chat and, if present, in the mod menu.</summary>
        public static void Press()
        {
            SaveHint result = Request.Press(NetSystem.IsServer, OnBoard);
            string hint = SaveRequest.Text(result, MenuBridge.English);
            Plugin.Log.LogInfo("Save: " + hint);
            Chat.Local(hint);
            MenuBridge.Notify(hint, result == SaveHint.Queued ? "ok" : "warn");
        }

        /// <summary>For the mod menu: why saving is not possible right now, otherwise null.</summary>
        public static string BlockedReason(bool english) =>
            !NetSystem.IsServer ? SaveRequest.Text(SaveHint.NotHost, english)
            : !OnBoard ? SaveRequest.Text(SaveHint.NoBoard, english)
            : null;

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.Start))]
        private static void BoardStart() => Request.Reset();

        [HarmonyPrefix, HarmonyPatch(typeof(GameBoardController), "Save")]
        private static void BeforeSave(ref bool writeToDisk, out bool __state)
        {
            __state = false;
            try
            {
                if (_maxTurnSaves.Value > 0)
                    GameManager.MaxTurnSaves = _maxTurnSaves.Value;
                writeToDisk = Request.OnGameSave(writeToDisk, out bool manual);
                __state = manual;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Save (before): " + e);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), "Save")]
        private static void AfterSave(GameBoardController __instance, bool writeToDisk, bool __state)
        {
            try
            {
                if (!writeToDisk)
                    return;
                int turn = __instance.CurTurnNum;
                if (__state)
                    Chat.Announce(SaveRequest.Saved(turn, manual: true, MenuBridge.English));
                if (_backup.Value)
                    Backup(turn);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Save (after): " + e);
            }
        }

        private static void Backup(int turn)
        {
            string source = GameManager.GetSavePath();
            if (!File.Exists(source))
            {
                Plugin.Log.LogWarning("Backup: save file not found: " + source);
                return;
            }
            string dir = BackupDir;
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, SaveBackups.FileName(DateTime.Now, turn));
            File.Copy(source, target, overwrite: true);
            Plugin.Log.LogInfo("Backup: " + target);

            var names = Directory.GetFiles(dir).Select(Path.GetFileName);
            foreach (string old in SaveBackups.SelectToDelete(names, _keepCount.Value, _maxAgeDays.Value, DateTime.Now))
            {
                try { File.Delete(Path.Combine(dir, old)); }
                catch (Exception e) { Plugin.Log.LogWarning("Deleting backup failed: " + old + ": " + e.Message); }
            }
        }
    }
}
