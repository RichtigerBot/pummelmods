using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using HostTools.Logic;
using TMPro;
using UnityEngine;
using ZP.Net;

namespace HostTools
{
    /// <summary>
    /// House rule "give gifts" (task 025): the host gives items, keys and trophies to players from an own window
    /// (<see cref="ItemWindow"/>). Uses the game's own <see cref="BoardPlayer.GiveItem"/>, <see cref="BoardPlayer.GiveGold"/>
    /// and <see cref="BoardPlayer.GiveTrophy"/>; the values are server-owned net variables, so players without the mod stay
    /// in sync. Every grant is announced in chat. Default: off. Config section and keys keep their first name (GiveItems).
    /// </summary>
    internal static class ItemGiver
    {
        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<KeyboardShortcut> _key;

        public static string KeyName => _key.Value.ToString();

        public static void Bind(ConfigFile cfg)
        {
            _enabled = cfg.Bind("GiveItems", "Enabled", false,
                MenuText.Desc("Hausregel: Der Host kann auf dem Brett Items, Schlüssel und Pokale an Spieler und Bots verteilen. Jede Vergabe wird im Chat angesagt. Nur beim Host.",
                    "Geschenke verteilen", "Give gifts",
                    "House rule: the host can give items, keys and trophies to players and bots on the board. Every grant is announced in chat. Host only.",
                    "Geschenke verteilen", "Give gifts"));
            _key = cfg.Bind("GiveItems", "Key", new KeyboardShortcut(KeyCode.F2),
                MenuText.Desc("Host: Öffnet und schließt das Fenster „Geschenke verteilen“ für Items, Schlüssel und Pokale (nur bei eingeschalteter Hausregel, nur auf dem Brett).",
                    "Taste: Geschenke verteilen", "Key: give gifts",
                    "Host: opens and closes the \"Give gifts\" window for items, keys and trophies (only with the house rule on, only on the board)."));
        }

        /// <summary>From Plugin.Update.</summary>
        public static void Update()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                // Never leave the game without input: throw the window away, it is built anew on the next opening.
                Plugin.Log.LogError("Give gifts (window): " + e);
                ItemWindow.Destroy();
            }
        }

        private static void Step()
        {
            if (_key.Value.IsDown() && !MenuBridge.IsOpen && !TypingInField())
            {
                if (ItemWindow.IsOpen)
                    ItemWindow.Close();
                else
                    TryOpen();
            }
            else if (ItemWindow.IsOpen)
            {
                // e.g. a minigame starts: the window must not keep the host's input then
                string reason = BlockedReason(MenuBridge.English);
                if (reason != null)
                {
                    ItemWindow.Close();
                    Hint(reason);
                }
            }
            ItemWindow.Tick();
        }

        private static void TryOpen()
        {
            string reason = BlockedReason(MenuBridge.English);
            if (reason != null)
                Hint(reason);
            else
                ItemWindow.Open();
        }

        /// <summary>
        /// Only in the board phases in which the board is really shown. While the board players are inactive
        /// (minigame) the game does not transmit their values, clients would miss the change.
        /// </summary>
        private static bool OnBoard()
        {
            GameBoardController board = GameManager.Board;
            if (GameManager.partyGameMode != PartyGameMode.BoardGame || board == null
                || GameManager.ItemList == null || !GameManager.ItemList.IsSetup)
                return false;
            switch (board.BoardState)
            {
                case GameBoardState.DetermineTurnOrder:
                case GameBoardState.SpawnGoal:
                case GameBoardState.PrePlayTurns:
                case GameBoardState.PlayTurns:
                    break;
                default:
                    return false;
            }
            List<GamePlayer> players = Players();
            return players.Count > 0 && players.All(p => p.BoardObject != null && p.BoardObject.gameObject.activeInHierarchy);
        }

        private static string BlockedReason(bool english) =>
            ItemGrants.BlockedReason(NetSystem.IsServer, _enabled.Value, OnBoard(), english);

        public static List<GamePlayer> Players()
        {
            var list = new List<GamePlayer>();
            for (int i = 0; i < GameManager.PlayerCount; i++)
            {
                GamePlayer p = GameManager.GetPlayerAt(i);
                if (p != null)
                    list.Add(p);
            }
            return list;
        }

        private static readonly ItemDetails[] NoItems = new ItemDetails[0];

        /// <summary>Items enabled in the lobby rules (the game's own list for the running match).</summary>
        public static ItemDetails[] ActiveItems()
        {
            ItemList list = GameManager.ItemList;
            return list != null && list.IsSetup && list.enabledItems != null ? list.enabledItems : NoItems;
        }

        /// <summary>Entry for the mod menu (Host Tools page); switch and key come from the config.</summary>
        public static IEnumerable<object> MenuItems(bool en)
        {
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = en ? "Give gifts" : "Geschenke verteilen",
                ["Label"] = en ? "Open \"Give gifts\"" : "Geschenke verteilen öffnen",
                ["Detail"] = en
                    ? "Opens the window to give items, keys and trophies to players. Every grant is announced in chat. Host only, on the board only."
                    : "Öffnet das Fenster zum Verteilen von Items, Schlüsseln und Pokalen. Jede Vergabe wird im Chat angesagt. Nur Host, nur auf dem Brett.",
                ["Key"] = KeyName,
                ["Blocked"] = (Func<string>)(() => BlockedReason(MenuBridge.English)),
                ["Run"] = (Action)(() =>
                {
                    MenuBridge.Close(); // first, so that it gives the cursor back before the window takes it
                    TryOpen();
                }),
            };
        }

        /// <summary>Message only for the host: as a toast of the mod menu, without it in the own chat.</summary>
        private static void Hint(string text)
        {
            Plugin.Log.LogInfo("Give gifts: " + text);
            if (!MenuBridge.Notify(Announcements.Escape(text), "warn", 4f) && NetSystem.IsConnected)
                Chat.Local(text);
        }

        /// <summary>Typing into a text field right now (e.g. chat): then the key does nothing.</summary>
        private static bool TypingInField()
        {
            var es = UnityEngine.EventSystems.EventSystem.GetSystem(0); // like the game's chat
            GameObject go = es != null ? es.currentSelectedGameObject : null;
            if (go == null)
                return false;
            var tmp = go.GetComponent<TMP_InputField>();
            var legacy = go.GetComponent<UnityEngine.UI.InputField>();
            return (tmp != null && tmp.isFocused) || (legacy != null && legacy.isFocused);
        }

        /// <summary>
        /// The game's own icon for keys or trophies with its tint, from the price buttons of the board dialog.
        /// Only referenced, never copied. Null if not found: then the tile shows only the name.
        /// </summary>
        public static Sprite CurrencyIcon(GiftKind kind, out Color tint)
        {
            tint = Color.white;
            try
            {
                bool keys = kind == GiftKind.Keys;
                InteractionDialogUI dialog = GameManager.UIController != null ? GameManager.UIController.BoardPopupDialog : null;
                if (dialog == null || dialog.buttons == null)
                    return null;
                foreach (InteractionDialogButton b in dialog.buttons)
                {
                    if (b == null)
                        continue;
                    Traverse t = Traverse.Create(b);
                    var icon = t.Field(keys ? "m_keyIcon" : "m_trophyIcon").GetValue<Sprite>();
                    if (icon == null || icon.texture == null)
                        continue;
                    Traverse color = t.Field(keys ? "m_goldColor" : "m_trophyColor");
                    if (color.FieldExists())
                        tint = color.GetValue<Color32>();
                    return icon;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Give gifts: no icon for {kind}: {e.Message}");
            }
            return null;
        }

        private static int Stock(BoardPlayer bp, GiftKind kind, ItemDetails item) =>
            kind == GiftKind.Keys ? bp.Gold : kind == GiftKind.Trophies ? bp.GoalScore : bp.inventory[item.itemIndex];

        /// <summary>The game's own way for each kind. In team mode it copies the new value to the whole team itself.</summary>
        private static void GiveTo(BoardPlayer bp, GiftKind kind, ItemDetails item, int count)
        {
            switch (kind)
            {
                case GiftKind.Keys:
                    bp.GiveGold(count);
                    break;
                case GiftKind.Trophies:
                    // Like the game's map action, cost 0. Without the currency display: that would also credit the host's own
                    // account (unlocks, achievement). The game checks for the win itself after the next landing or the round.
                    bp.GiveTrophy(1, 0, true, count, false);
                    break;
                default:
                    for (int n = 0; n < count; n++) // spacing like GiveItems
                        bp.GiveItem(item.itemIndex, true, 1.25f * (n - (count - 1) / 2f) * Vector3.right);
                    break;
            }
        }

        /// <summary>Give the gift to all selected players and announce it (item only for that kind). False: something did not work, see message.</summary>
        public static bool Give(ICollection<int> selected, GiftKind kind, ItemDetails item, int amount, out string message)
        {
            bool english = MenuBridge.English;
            message = BlockedReason(english);
            if (message != null)
                return false;
            if (selected.Count == 0)
            {
                message = ItemGrants.NoPlayer(english);
                return false;
            }
            bool teams = GameManager.PlayingTeamMode;
            List<GamePlayer> players = Players();
            List<ItemGrants.Player> all = players.Select(p => new ItemGrants.Player
            {
                Id = p.GlobalID, Name = p.Name, Team = teams && p.GameTeam != null ? p.GameTeam.TeamID : (int?)null,
            }).ToList();
            List<ItemGrants.Player> recipients = ItemGrants.Recipients(all, selected);
            if (recipients.Count == 0 || (kind == GiftKind.Item && (item == null || !ActiveItems().Contains(item))))
            {
                message = ItemGrants.Gone(english);
                return false;
            }

            var results = new List<ItemGrants.Result>();
            bool failed = false;
            foreach (ItemGrants.Player r in recipients)
            {
                BoardPlayer bp = players.First(p => p.GlobalID == r.Id).BoardObject;
                int before = Stock(bp, kind, item);
                int fitting = ItemGrants.Fitting(kind, before, amount);
                bool error = false;
                try
                {
                    // Check the limit first: the game shows the effect even when nothing fits, and keys would overflow.
                    if (fitting > 0)
                        GiveTo(bp, kind, item, fitting);
                }
                catch (Exception e)
                {
                    error = failed = true;
                    Plugin.Log.LogError($"Give gifts ({r.Name}): {e}");
                }
                // Announce what really arrived. After an error this is not a full inventory.
                int given = Stock(bp, kind, item) - before;
                results.Add(new ItemGrants.Result { Name = r.Name, Wanted = error ? given : amount, Given = given });
            }

            string name = kind == GiftKind.Item ? item.TranslatedName : null;
            string announcement = ItemGrants.Announcement(results, kind, name, ItemGrants.IsEveryone(all, recipients), teams, english);
            if (announcement != null)
                Chat.Announce(announcement);
            string full = ItemGrants.FullNotice(results, kind, name, english);
            if (full != null)
                Plugin.Log.LogInfo("Give gifts: " + full);
            message = string.Join(". ", new[] { announcement, full, failed ? ItemGrants.Failed(english) : null }.Where(t => t != null));
            return full == null && !failed;
        }
    }
}
