using System;
using System.Collections.Generic;
using System.Linq;
using HostTools.Logic;

namespace HostTools
{
    /// <summary>
    /// "Give gifts" (items, keys, trophies) without Unity: who gets something, how much fits, and the texts (shown in the game).
    /// </summary>
    public static class ItemGrants
    {
        public const string HintNotHost = "Nur der Host kann Geschenke verteilen.";
        public const string HintDisabled = "Hausregel „Geschenke verteilen“ ist aus. Einschalten: Mod-Menü, Seite Host-Tools.";
        public const string HintNotOnBoard = "Geschenke verteilen geht nur auf dem Brett, nicht im Minigame oder auf dem Ergebnisbildschirm.";
        public const string HintGone = "Spieler oder Item nicht mehr verfügbar.";
        public const string HintNoPlayer = "Kein Spieler ausgewählt.";
        public const string HintFailed = "Vergabe fehlgeschlagen, siehe BepInEx-Log.";

        public static string NoPlayer(bool english) => english ? "No player selected." : HintNoPlayer;
        public static string Gone(bool english) => english ? "Player or item no longer available." : HintGone;
        public static string Failed(bool english) => english ? "Giving failed, see the BepInEx log." : HintFailed;

        public sealed class Player
        {
            public int Id;
            public string Name;
            /// <summary>Team, or null without team mode. Team members share items, keys and trophies.</summary>
            public int? Team;
        }

        public sealed class Result
        {
            public string Name;
            public int Wanted, Given;
        }

        /// <summary>Why giving is not possible right now, otherwise null.</summary>
        public static string BlockedReason(bool isHost, bool enabled, bool onBoard, bool english) =>
            !isHost ? (english ? "Only the host can give gifts." : HintNotHost)
            : !enabled ? (english ? "The house rule \"Give gifts\" is off. Switch it on in the mod menu, Host Tools page." : HintDisabled)
            : !onBoard ? (english ? "Giving gifts only works on the board, not in a minigame or on the results screen." : HintNotOnBoard)
            : null;

        /// <summary>
        /// Who gets the gift for the selected player ids. In team mode items, keys and trophies are shared by the team
        /// (the game copies them to every member), so there is one recipient per team, no matter how many of its members are selected; its name lists them.
        /// Ids of players who are gone are ignored.
        /// </summary>
        public static List<Player> Recipients(IEnumerable<Player> players, ICollection<int> selected)
        {
            var result = new List<Player>();
            var teams = new Dictionary<int, Player>();
            foreach (Player p in players.Where(p => selected.Contains(p.Id)))
            {
                if (p.Team.HasValue && teams.TryGetValue(p.Team.Value, out Player first))
                {
                    first.Name += " + " + p.Name;
                    continue;
                }
                var recipient = new Player { Id = p.Id, Name = p.Name, Team = p.Team };
                result.Add(recipient);
                if (p.Team.HasValue)
                    teams[p.Team.Value] = recipient;
            }
            return result;
        }

        /// <summary>Do the recipients cover every player (in team mode: every team)? With a single one the name says more.</summary>
        public static bool IsEveryone(IEnumerable<Player> players, IReadOnlyCollection<Player> recipients)
        {
            List<Player> all = players.ToList();
            int solo = all.Count(p => !p.Team.HasValue);
            int teams = all.Where(p => p.Team.HasValue).Select(p => p.Team.Value).Distinct().Count();
            return recipients.Count > 1 && recipients.Count == solo + teams;
        }

        /// <summary>How many of the wanted amount still fit.</summary>
        public static int Fitting(GiftKind kind, int current, int wanted) =>
            Math.Max(0, Math.Min(wanted, Gifts.Limit(kind) - current));

        /// <summary>Chat announcement of what was really given, null if nothing was. The item name only matters for items.</summary>
        public static string Announcement(IReadOnlyList<Result> results, GiftKind kind, string item, bool everyone, bool teams, bool english)
        {
            List<Result> given = results.Where(r => r.Given > 0).ToList();
            if (given.Count == 0)
                return null;
            if (everyone && given.Count == results.Count && given.All(r => r.Given == given[0].Given))
                return (english ? $"Host gives {(teams ? "all teams" : "everyone")}: " : $"Host gibt {(teams ? "allen Teams" : "allen")}: ")
                    + Amount(kind, given[0].Given, item, english);
            string suffix = !teams ? "" : english ? " (team stock)" : " (Teamvorrat)";
            return (english ? "Host gives " : "Host gibt ") + string.Join("; ", given.GroupBy(r => r.Given)
                .Select(g => $"{string.Join(", ", g.Select(r => r.Name + suffix))}: {Amount(kind, g.Key, item, english)}"));
        }

        /// <summary>Message for the host about what did not fit, null if everything did.</summary>
        public static string FullNotice(IReadOnlyList<Result> results, GiftKind kind, string item, bool english)
        {
            List<string> missing = results.Where(r => r.Given < r.Wanted)
                .Select(r => english ? $"{r.Name} ({r.Given} of {r.Wanted} given)" : $"{r.Name} ({r.Given} von {r.Wanted} vergeben)").ToList();
            if (missing.Count == 0)
                return null;
            string most = Amount(kind, Gifts.Limit(kind), item, english);
            string limit = kind == GiftKind.Item
                ? (english ? $"Inventory full, more than {most} is not possible" : $"Inventar voll, mehr als {most} geht nicht")
                : english ? $"More than {most} is not possible" : $"Mehr als {most} gehen nicht";
            return $"{limit}: {string.Join(", ", missing)}";
        }

        private static string Amount(GiftKind kind, int count, string item, bool english) =>
            kind == GiftKind.Keys ? (!english ? $"{count} Schlüssel" : count == 1 ? "1 key" : $"{count} keys")
            : kind == GiftKind.Trophies ? english ? (count == 1 ? "1 trophy" : $"{count} trophies") : (count == 1 ? "1 Pokal" : $"{count} Pokale")
            : count == 1 ? item : $"{count}× {item}";
    }
}
