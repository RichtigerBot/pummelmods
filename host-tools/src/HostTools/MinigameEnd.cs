using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using ZP.Net;

namespace HostTools
{
    /// <summary>
    /// End a minigame early (up to 0.1.1 the separate mod minigame-skip): the host ends a running minigame
    /// the same way as the built-in pause menu button, scoring "current standings" or "no scoring".
    /// Other players do not need the mod for this.
    /// </summary>
    internal static class MinigameEnd
    {
        private const string OldGuid = "minigameskip.pummelparty";

        private static ConfigEntry<KeyboardShortcut> _hotkey;
        private static ConfigEntry<bool> _pauseMenuForAll;
        private static readonly SkipFlow Flow = new SkipFlow();
        private static MinigameController _lastMinigame;
        private static GUIStyle _box;
        private static bool _inMenuStyle;    // choice and hints are shown by the mod menu, not here
        private static float _hintShownUntil; // hint already passed on to the mod menu
        private static bool _checkedOldMod;
        private static bool _oldModLoaded;

        /// <summary>Off while the old separate mod minigame-skip is still loaded (otherwise it would run twice).</summary>
        private static bool Active => !_oldModLoaded;

        public static void Bind(ConfigFile cfg)
        {
            SkipConfigMigration.OldValues old = ReadOldConfig(cfg);
            const string s = SkipConfigMigration.Section;
            _hotkey = cfg.Bind(s, "Key", new KeyboardShortcut(KeyCode.F3),
                MenuText.Desc("Host: Öffnet während eines Minigames die Auswahl zum vorzeitigen Beenden. Nochmal drücken = abbrechen.",
                    "Taste: Minigame beenden", "Key: end minigame",
                    "Host: opens the choice to end the running minigame early. Press again = cancel.",
                    "Minigame beenden", "End minigame"));
            _pauseMenuForAll = cfg.Bind(s, "PauseMenuButtonForAll", true,
                MenuText.Desc("Den eingebauten Knopf „Minigame überspringen“ im Pausemenü für alle Minigames zeigen (das Spiel zeigt ihn sonst nur bei Workshop-Minigames). Wertung dort: Zwischenstand.",
                    "Pausenmenü-Knopf für alle Minigames", "Pause menu button for all minigames",
                    "Show the built-in Skip minigame button in the pause menu for all minigames (the game normally shows it only for workshop minigames). Scoring there: current standings."));
            if (old != null)
                ApplyOld(cfg, old);
        }

        /// <summary>Read the old minigame-skip config if it has not been taken over yet.</summary>
        private static SkipConfigMigration.OldValues ReadOldConfig(ConfigFile cfg)
        {
            try
            {
                string oldPath = Path.Combine(Paths.ConfigPath, SkipConfigMigration.OldFileName);
                string current = File.Exists(cfg.ConfigFilePath) ? File.ReadAllText(cfg.ConfigFilePath) : null;
                if (!SkipConfigMigration.Needed(current, File.Exists(oldPath)))
                    return null;
                return SkipConfigMigration.Read(File.ReadAllText(oldPath));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Reading minigame-skip settings: " + e.Message);
                return null;
            }
        }

        private static void ApplyOld(ConfigFile cfg, SkipConfigMigration.OldValues old)
        {
            try
            {
                if (old.Key != null)
                    _hotkey.Value = KeyboardShortcut.Deserialize(old.Key);
                if (old.PauseMenuForAll.HasValue)
                    _pauseMenuForAll.Value = old.PauseMenuForAll.Value;
                cfg.Save();
                Plugin.Log.LogInfo($"Settings taken over from {SkipConfigMigration.OldFileName} (key {_hotkey.Value}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Taking over minigame-skip settings: " + e.Message);
            }
        }

        /// <summary>May it be ended now? Only during countdown and play, not in the middle of the round end.</summary>
        internal static bool CanSkipNow()
        {
            MinigameController mg = GameManager.Minigame;
            if (mg == null || GameManager.CurrentMinigameDef == null)
                return false;
            MinigameControllerState s = mg.State;
            return s == MinigameControllerState.Countdown
                || s == MinigameControllerState.StartPlay
                || s == MinigameControllerState.Playing;
        }

        public static void Update()
        {
            if (!_checkedOldMod)
            {
                // Only in the first Update: then the chainloader has loaded all plugins.
                _checkedOldMod = true;
                _oldModLoaded = Chainloader.PluginInfos.ContainsKey(OldGuid);
                if (_oldModLoaded)
                    Plugin.Log.LogWarning("The old mod Minigame Skip is still installed (BepInEx/plugins/MinigameSkip). "
                        + "Host Tools contains it now; \"End minigame\" stays off here until the old folder is deleted.");
            }
            if (!Active)
                return;

            MinigameController mg = GameManager.Minigame;
            if (mg != null && !ReferenceEquals(mg, _lastMinigame))
            {
                _lastMinigame = mg;
                ForcedEnd.Reset();
            }

            bool isHost = NetSystem.IsServer;
            bool canSkip = CanSkipNow();
            float now = Time.unscaledTime;
            Flow.Tick(isHost, canSkip, now);

            // Always the own small choice (1/2), also with the mod menu installed; the menu keeps its buttons.
            if (_hotkey.Value.IsDown())
                Flow.PressHotkey(isHost, canSkip, now);

            if (Flow.IsChoosing)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                    Execute(Flow.Choose(SkipMode.Intermediate, isHost, CanSkipNow(), now));
                else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                    Execute(Flow.Choose(SkipMode.NoScore, isHost, CanSkipNow(), now));
            }
            ShowInMenuStyle();
        }

        /// <summary>Choice and hints as card and notification of the mod menu; without it <see cref="OnGUI"/> draws them.</summary>
        private static void ShowInMenuStyle()
        {
            bool en = MenuBridge.English;
            if (Flow.IsChoosing)
                _inMenuStyle = MenuBridge.Card("end-minigame", Question(en), new[]
                {
                    "[1]  " + Standings(en), "[2]  " + NoScoring(en), $"-[{_hotkey.Value}]  " + CancelLabel(en),
                }, Pressed);
            else if (Flow.Hint != null && Flow.HintUntil != _hintShownUntil)
            {
                _hintShownUntil = Flow.HintUntil;
                _inMenuStyle = MenuBridge.Notify(SkipFlow.Text(Flow.Hint.Value, en), Flow.Hint == SkipHint.Cancelled ? null : "warn", SkipFlow.HintSeconds);
            }
        }

        private static string Question(bool en) => en ? "End minigame early?" : "Minigame vorzeitig beenden?";
        private static string Standings(bool en) => en ? "Score current standings" : "Zwischenstand werten";
        private static string NoScoring(bool en) => en ? "No scoring (everyone 1st)" : "Ohne Wertung (alle Platz 1)";
        private static string CancelLabel(bool en) => en ? "Cancel" : "Abbrechen";

        private static void Pressed(int button)
        {
            float now = Time.unscaledTime;
            if (button == 2)
                Flow.Cancel(now);
            else
                Execute(Flow.Choose(button == 0 ? SkipMode.Intermediate : SkipMode.NoScore, NetSystem.IsServer, CanSkipNow(), now));
        }

        /// <summary>Entries for the mod menu (Host Tools page).</summary>
        public static IEnumerable<object> MenuItems(bool en)
        {
            if (!Active)
                yield break;
            Func<string> blocked = () => BlockedReason(NetSystem.IsServer, CanSkipNow(), MenuBridge.English);
            string key = _hotkey.Value.ToString();
            string section = en ? "End minigame" : "Minigame beenden";
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = section, ["Label"] = Standings(en),
                ["Detail"] = en
                    ? "Ends the running minigame right away. Places follow the current score, then the game continues normally. Host only."
                    : "Beendet das laufende Minigame sofort. Platzierung nach dem aktuellen Punktestand, danach geht es normal weiter. Nur Host.",
                ["Key"] = key, ["Blocked"] = blocked, ["Run"] = (Action)(() => RunFromMenu(SkipMode.Intermediate)),
            };
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = section, ["Label"] = NoScoring(en),
                ["Detail"] = en ? "Ends the running minigame right away, everyone gets 1st place. Host only." : "Beendet das laufende Minigame sofort, alle bekommen Platz 1. Nur Host.",
                ["Key"] = key, ["Blocked"] = blocked, ["Run"] = (Action)(() => RunFromMenu(SkipMode.NoScore)),
            };
        }

        private static string BlockedReason(bool isHost, bool canSkip, bool english = false) =>
            !isHost ? SkipFlow.Text(SkipHint.NotHost, english)
            : !canSkip ? SkipFlow.Text(SkipHint.NotRunning, english)
            : null;

        private static void RunFromMenu(SkipMode mode)
        {
            if (BlockedReason(NetSystem.IsServer, CanSkipNow()) != null)
                return;
            MenuBridge.Close();
            Execute(mode);
        }

        private static void Execute(SkipMode? mode)
        {
            if (!mode.HasValue)
                return;
            MinigameController mg = GameManager.Minigame;
            if (mg == null)
                return;
            Plugin.Log.LogInfo($"Minigame '{GameManager.CurrentMinigameDef?.minigameName}' is ended early, scoring: {mode.Value}");
            ForcedEnd.Request(mode.Value);
            // Same call as the built-in pause menu button (GameUIController, PauseSkipMinigame).
            mg.EndRound(0f, 0f, forceEnd: true);
        }

        public static void OnGUI()
        {
            if (!Active || _inMenuStyle || (!Flow.IsChoosing && Flow.Hint == null))
                return;
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { fontSize = 20, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _box.normal.textColor = Color.white;
            }
            bool en = MenuBridge.English;
            float w = 560f;
            float x = (Screen.width - w) / 2f;
            if (!Flow.IsChoosing)
            {
                GUI.Box(new Rect(x, 40f, w, 50f), SkipFlow.Text(Flow.Hint.Value, en), _box);
                return;
            }
            GUI.Box(new Rect(x, 40f, w, 190f), Question(en) + "\n\n\n\n", _box);
            float now = Time.unscaledTime;
            bool isHost = NetSystem.IsServer;
            if (GUI.Button(new Rect(x + 20f, 100f, w - 40f, 36f), "[1] " + Standings(en)))
                Execute(Flow.Choose(SkipMode.Intermediate, isHost, CanSkipNow(), now));
            else if (GUI.Button(new Rect(x + 20f, 140f, w - 40f, 36f), "[2] " + NoScoring(en)))
                Execute(Flow.Choose(SkipMode.NoScore, isHost, CanSkipNow(), now));
            else if (GUI.Button(new Rect(x + 20f, 180f, w - 40f, 36f), $"[{_hotkey.Value}] " + CancelLabel(en)))
                Flow.Cancel(now);
        }

        private static readonly AccessTools.FieldRef<SkipMinigameButton, Button> ButtonRef =
            AccessTools.FieldRefAccess<SkipMinigameButton, Button>("m_button");

        /// <summary>
        /// Built-in pause menu button: also show it for normal minigames.
        /// Clickable like the original only for the host, and only in a safe state.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(SkipMinigameButton), "Update")]
        private static void SkipButtonUpdate(SkipMinigameButton __instance)
        {
            try
            {
                if (!Active || !_pauseMenuForAll.Value)
                    return;
                bool show = GameManager.Minigame != null && GameManager.CurrentMinigameDef != null;
                __instance.gameObject.SetActive(show);
                Button b = ButtonRef(__instance);
                if (b != null)
                    b.interactable = show && NetSystem.IsServer && CanSkipNow();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("SkipMinigameButton: " + e);
            }
        }

        /// <summary>
        /// Every early end passes here: on the host directly from EndRound,
        /// on clients via RPCStartNewRound. Read only, the flow stays unchanged.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MinigameController), "NewRound")]
        private static void NewRound(bool forceEnd)
        {
            try
            {
                if (Active && forceEnd)
                    ForcedEnd.Begin(NetSystem.IsServer, GameManager.CurrentMinigameDef?.minigameName);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("NewRound: " + e);
            }
        }

        /// <summary>
        /// "No scoring": before the host calculates the result and sends it to everyone,
        /// everyone gets the same score → everyone shares 1st place.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(ActionShowMinigameResults), nameof(ActionShowMinigameResults.SerializeAction))]
        private static void ShowResults(bool write)
        {
            try
            {
                if (!Active || !write || !NetSystem.IsServer || !ForcedEnd.TakeNoScore())
                    return;
                for (int i = 0; i < GameManager.PlayerCount; i++)
                {
                    GamePlayer p = GameManager.GetPlayerAt(i);
                    if (p != null)
                        p.MinigameScore = 0;
                }
                Plugin.Log.LogInfo("No scoring: all players set to 1st place.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("ShowResults: " + e);
            }
        }
    }
}
