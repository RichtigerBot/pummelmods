using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using ZP.Net;

namespace HostTools
{
    /// <summary>
    /// House rule "consolation items" (task 009): whoever was often near the bottom in the last minigames gets
    /// an item from a fixed list with the result. Host only; the item is part of the regular
    /// minigame result and the game hands it out to everyone. Default: off.
    /// </summary>
    internal static class Consolation
    {
        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<int> _window, _minBad, _badPlaces, _cooldown;
        private static ConfigEntry<string> _items;

        private static readonly ConsolationSettings Settings = new ConsolationSettings();
        private static readonly LossTracker Players = new LossTracker(Settings);
        private static readonly LossTracker Teams = new LossTracker(Settings);
        private static readonly Random Rand = new Random(); // own random, the game's RNG stays untouched
        private static List<int> _itemIds = new List<int>();
        private static bool _rulesAnnounced;

        public static bool Enabled => _enabled.Value;

        public static void Bind(ConfigFile cfg)
        {
            const string s = "ConsolationItems";
            _enabled = cfg.Bind(s, "Enabled", false,
                MenuText.Desc("Hausregel: Wer oft hinten liegt, bekommt nach einem Minigame ein Trost-Item. Wird im Chat angesagt. Nur beim Host.",
                    "Trost-Items aktiv", "Consolation items",
                    "House rule: whoever is often near the bottom gets a consolation item after a minigame. Announced in chat. Host only.", "Trost-Items", "Consolation items"));
            _window = cfg.Bind(s, "Window", 5,
                MenuText.Desc("Wie viele der letzten Minigames der laufenden Partie zählen.",
                    "Zählende Minigames", "Minigames counted",
                    "How many of the most recent minigames of the current match count."));
            _minBad = cfg.Bind(s, "MinTimesAtBottom", 3,
                MenuText.Desc("So oft muss man im Fenster hinten gelegen haben.",
                    "Mindestens hinten", "Times at the bottom",
                    "How often a player must have been near the bottom within that window."));
            _badPlaces = cfg.Bind(s, "BottomPlaces", 2,
                MenuText.Desc("Wie viele der hintersten Plätze als „hinten“ zählen (2 = letzter und vorletzter). Bei 2 Teilnehmern zählt nur der letzte.",
                    "Hinterste Plätze", "Bottom places",
                    "How many of the last places count as the bottom (2 = last and second to last). With 2 players only last place counts."));
            _cooldown = cfg.Bind(s, "Cooldown", 3,
                MenuText.Desc("Nach einem Trost-Item so viele Minigames Pause.",
                    "Pause danach (Minigames)", "Cooldown (minigames)",
                    "Number of minigames without a consolation item after one was given."));
            _items = cfg.Bind(s, "Items", "BoxingGlove, HealthKit, Magnet, BeeHive, Eggplant",
                MenuText.Desc("Kommagetrennte Liste, aus der zufällig gezogen wird. Mögliche Namen: " + string.Join(", ", Enum.GetNames(typeof(Items))) +
                ". In den Spielregeln deaktivierte Items werden übersprungen.",
                    "Items", "Items",
                    "Comma separated list to draw from at random. Items disabled in the game rules are skipped."));
            Apply();
            cfg.SettingChanged += (_, __) => Apply();
        }

        private static void Apply()
        {
            Settings.Window = _window.Value;
            Settings.MinBadResults = _minBad.Value;
            Settings.BadPlaces = _badPlaces.Value;
            Settings.Cooldown = _cooldown.Value;
            var unknown = new List<string>();
            _itemIds = ItemPicker.ParseList(_items.Value,
                n => Enum.TryParse(n, true, out Items it) && Enum.IsDefined(typeof(Items), it) ? (int?)(int)it : null, unknown);
            if (unknown.Count > 0)
                Plugin.Log.LogWarning("Consolation items: unknown items ignored: " + string.Join(", ", unknown));
        }

        private static bool IsActiveItem(int id)
        {
            try { return GameManager.GetItemFromEnum((Items)id)?.GetIsActive() == true; }
            catch { return false; }
        }

        private static string ItemName(int id)
        {
            try { return GameManager.GetItemFromEnum((Items)id)?.TranslatedName ?? ((Items)id).ToString(); }
            catch { return ((Items)id).ToString(); }
        }

        private static void AnnounceRulesOnce()
        {
            if (_rulesAnnounced)
                return;
            _rulesAnnounced = true;
            bool en = MenuBridge.English;
            Chat.Announce(Announcements.RulesActive(Announcements.ConsolationRule(Settings.Window, Settings.MinBadResults, en), en));
        }

        /// <summary>New match → reset the statistics.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.Start))]
        private static void BoardStart()
        {
            Players.Reset();
            Teams.Reset();
            _rulesAnnounced = false;
        }

        /// <summary>Solo mode: after the host's regular item calculation.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(MinigameResults), nameof(MinigameResults.CalculateItemsForPlayers))]
        private static void AfterPlayerItems(MinigameResults __instance)
        {
            try
            {
                if (!Enabled || !NetSystem.IsServer)
                    return;
                MinigameResults r = __instance;
                var placements = new List<KeyValuePair<int, int>>();
                for (int i = 0; i < r.players.Count; i++)
                    placements.Add(new KeyValuePair<int, int>(r.players[i].GlobalID, r.placements[i]));
                if (!Players.Record(placements))
                    return;
                AnnounceRulesOnce();

                for (int i = 0; i < r.players.Count; i++)
                {
                    int key = r.players[i].GlobalID;
                    if (!Players.IsEligible(key) || r.itemIDs[i] != byte.MaxValue)
                        continue;
                    int item = ItemPicker.Pick(_itemIds, IsActiveItem, Rand);
                    if (item == ItemPicker.NoItem)
                        continue;
                    r.itemIDs[i] = (byte)item;
                    Players.MarkGiven(key);
                    Chat.Announce(Announcements.Consolation(r.players[i].Name, ItemName(item), Players.BadCount(key), Players.Played(key), MenuBridge.English));
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Consolation items (solo): " + e);
            }
        }

        /// <summary>Team mode: the consolation item goes to the team (first free item slot), not to single players.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(MinigameResults), nameof(MinigameResults.CalculateItemsForTeams))]
        private static void AfterTeamItems(MinigameResults __instance)
        {
            try
            {
                if (!Enabled || !NetSystem.IsServer)
                    return;
                MinigameResults r = __instance;
                int count = GameManager.GetActiveGameTeamCount();
                var placements = new List<KeyValuePair<int, int>>();
                for (int t = 0; t < r.teams.Count && t < r.teamPlacements.Length; t++)
                    placements.Add(new KeyValuePair<int, int>(r.teams[t].TeamID, r.teamPlacements[t]));
                if (!Teams.Record(placements))
                    return;
                AnnounceRulesOnce();

                for (int t = 0; t < placements.Count; t++)
                {
                    int key = placements[t].Key;
                    int slot1 = t, slot2 = t + count;
                    if (!Teams.IsEligible(key) || slot2 >= r.teamItemIDs.Length)
                        continue;
                    if (r.teamItemIDs[slot1] != byte.MaxValue || r.teamItemIDs[slot2] != byte.MaxValue)
                        continue; // team already gets something
                    int item = ItemPicker.Pick(_itemIds, IsActiveItem, Rand);
                    if (item == ItemPicker.NoItem)
                        continue;
                    r.teamItemIDs[slot1] = (byte)item;
                    Teams.MarkGiven(key);
                    string who = r.teams[t].TeamName;
                    if (string.IsNullOrEmpty(who))
                        who = "Team " + string.Join(", ", r.teams[t].GetTeamMembers().Select(p => p.Name));
                    Chat.Announce(Announcements.Consolation(who, ItemName(item), Teams.BadCount(key), Teams.Played(key), MenuBridge.English));
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Consolation items (team): " + e);
            }
        }
    }
}
